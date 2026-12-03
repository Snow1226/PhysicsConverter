using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

internal static class ElevatedInstallHelper
{
    [Serializable] internal sealed class RecoveryFile
    {
        public string relative;
        public string backup;
        public string sha256;
        public bool existed;
    }
    [Serializable] private sealed class SourceFile { public string relative; public string sha256; }
    [Serializable] private sealed class Manifest
    {
        public string staging;
        public string destination;
        public string work;
        public SourceFile[] files;
        public RecoveryFile[] recovery;
    }
    [Serializable] private sealed class Result { public bool success; public string error; public bool preserveBackup; }
    internal sealed class PlacementException : IOException
    {
        public bool PreserveBackup { get; }
        public PlacementException(string message, bool preserveBackup) : base(message) { PreserveBackup = preserveBackup; }
    }

    internal static bool IsAccessDenied(Exception error)
    {
        return error is UnauthorizedAccessException || (error is IOException && (error.HResult & 0xffff) == 5);
    }

    internal static bool Confirm(string destination)
    {
#if UNITY_EDITOR_WIN
        return EditorUtility.DisplayDialog("管理者権限でインストール / Administrator installation",
            "アクセスが拒否されました。ファイル配置だけを管理者権限で再試行しますか？\n" +
            "Retry file placement with administrator privileges?\n\n配置先 / Destination:\n" + destination +
            "\n\n続行するとWindowsのUAC確認が表示されます。ダウンロードやZIP展開は管理者権限で実行しません。",
            "続行 / Continue", "キャンセル / Cancel");
#else
        return false;
#endif
    }

    internal static async Task InstallAsync(string staging, string destination, string work,
        RecoveryFile[] recovery, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string encoded = CreateEncodedCommand(staging, destination, work, recovery);
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoProfile -NonInteractive -EncodedCommand " + encoded,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        try
        {
            using (var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true })
            {
                var completion = new TaskCompletionSource<int>();
                process.Exited += (_, __) => completion.TrySetResult(process.ExitCode);
                if (!process.Start()) throw new IOException("管理者プロセスを起動できませんでした。");
                if (process.HasExited) completion.TrySetResult(process.ExitCode);
                // Do not remove the staging directory until the elevated process finishes, even if the window closes.
                int exitCode = await completion.Task;
                string resultPath = Path.Combine(work, "elevated-result.json");
                if (!File.Exists(resultPath))
                    throw new PlacementException("管理者プロセスの結果を確認できません。作業フォルダー: " + work, true);
                var result = JsonUtility.FromJson<Result>(File.ReadAllText(resultPath));
                if (result == null || !result.success || exitCode != 0)
                    throw new PlacementException((result?.error ?? "管理者プロセスが失敗しました。") +
                        (result == null || result.preserveBackup ? "\nバックアップ: " + work : string.Empty), result == null || result.preserveBackup);
            }
        }
        catch (System.ComponentModel.Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("UAC確認がキャンセルされました。", exception);
        }
    }

    internal static string CreateEncodedCommand(string staging, string destination, string work, RecoveryFile[] recovery)
    {
        staging = Path.GetFullPath(staging);
        destination = Path.GetFullPath(destination);
        work = Path.GetFullPath(work);
        var files = new List<SourceFile>();
        foreach (string file in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
            files.Add(new SourceFile { relative = Path.GetRelativePath(staging, file), sha256 = HashFile(file) });
        var manifest = new Manifest { staging = staging, destination = destination, work = work,
            files = files.ToArray(), recovery = recovery ?? Array.Empty<RecoveryFile>() };
        string manifestPath = Path.Combine(work, "elevated-manifest.json");
        File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest), new UTF8Encoding(false));
        string path64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(manifestPath));
        string command = "$ErrorActionPreference='Stop'; $manifestPath=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + path64 + "')); " +
            "if ((Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash -ne '" + HashFile(manifestPath) + "') { throw 'Manifest changed' }; " +
            "$manifest=ConvertFrom-Json ([IO.File]::ReadAllText($manifestPath));\n" + Script;
        return Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
    }

    internal static string HashFile(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    private const string Script = @"$ErrorActionPreference = 'Stop'
$journal = [Collections.Generic.List[object]]::new()
$created = [Collections.Generic.List[string]]::new()
$recovered = $false
function Resolve-Child([string]$root, [string]$relative) {
    if ([IO.Path]::IsPathRooted($relative)) { throw 'Absolute relative path rejected' }
    $basePath = [IO.Path]::GetFullPath($root).TrimEnd('\', '/')
    $full = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $relative))
    if (-not $full.StartsWith($basePath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Path outside install root rejected' }
    for ($parent = $full; $parent.TrimEnd('\', '/') -ne $basePath; $parent = [IO.Path]::GetDirectoryName($parent)) {
        if ((Test-Path -LiteralPath $parent) -and ((Get-Item -LiteralPath $parent -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Linked path rejected' }
    }
    return $full
}
function Assert-Hash([string]$path, [string]$hash) {
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hash) { throw ('File changed: ' + $path) }
}
try {
    foreach ($file in $manifest.files) {
        $source = Resolve-Child $manifest.staging $file.relative
        Assert-Hash $source $file.sha256
        $null = Resolve-Child $manifest.destination $file.relative
    }
    foreach ($file in $manifest.recovery) {
        if ($file.existed) {
            $backup = Resolve-Child $manifest.work $file.backup
            Assert-Hash $backup $file.sha256
        }
    }
    for ($i = $manifest.recovery.Count - 1; $i -ge 0; $i--) {
        $file = $manifest.recovery[$i]
        $target = Resolve-Child $manifest.destination $file.relative
        if ($file.existed) {
            $backup = Resolve-Child $manifest.work $file.backup
            [IO.File]::Copy($backup, $target, $true)
        } elseif ([IO.File]::Exists($target)) { [IO.File]::Delete($target) }
    }
    $recovered = $true
    foreach ($file in $manifest.files) {
        $source = Resolve-Child $manifest.staging $file.relative
        $target = Resolve-Child $manifest.destination $file.relative
        if ([IO.Directory]::Exists($target)) { throw ('Destination is a directory: ' + $target) }
        $missing = [Collections.Generic.Stack[string]]::new()
        for ($dir = [IO.Path]::GetDirectoryName($target); -not [IO.Directory]::Exists($dir); $dir = [IO.Path]::GetDirectoryName($dir)) { $missing.Push($dir) }
        while ($missing.Count -gt 0) {
            $dir = $missing.Pop()
            $null = [IO.Directory]::CreateDirectory($dir)
            $created.Add($dir)
        }
        $existed = [IO.File]::Exists($target)
        $backup = Resolve-Child $manifest.work ('elevated-backups/' + $file.relative)
        if ($existed) {
            $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($backup))
            [IO.File]::Copy($target, $backup, $true)
        }
        $journal.Add([pscustomobject]@{ target = $target; backup = $backup; existed = $existed })
        [IO.File]::Copy($source, $target, $true)
    }
    $result = @{ success = $true; error = ''; preserveBackup = $false }
} catch {
    $message = $_.Exception.Message
    $restoreFailed = -not $recovered
    for ($i = $journal.Count - 1; $i -ge 0; $i--) {
        try {
            $file = $journal[$i]
            if ($file.existed) { [IO.File]::Copy($file.backup, $file.target, $true) }
            elseif ([IO.File]::Exists($file.target)) { [IO.File]::Delete($file.target) }
        } catch { $restoreFailed = $true }
    }
    for ($i = $created.Count - 1; $i -ge 0; $i--) {
        try {
            if ([IO.Directory]::Exists($created[$i]) -and [IO.Directory]::GetFileSystemEntries($created[$i]).Length -eq 0) { [IO.Directory]::Delete($created[$i]) }
        } catch { $restoreFailed = $true }
    }
    $result = @{ success = $false; error = $message; preserveBackup = $restoreFailed }
}
$resultPath = Resolve-Child $manifest.work 'elevated-result.json'
[IO.File]::WriteAllText($resultPath, ($result | ConvertTo-Json -Compress), [Text.UTF8Encoding]::new($false))
if ($result.success) { exit 0 } else { exit 1 }
";
}
