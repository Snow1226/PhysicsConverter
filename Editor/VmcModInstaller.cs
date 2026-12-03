using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

internal static class VmcModInstaller
{
    [Serializable] private sealed class Release { public string tag_name; public ReleaseAsset[] assets; }
    [Serializable] private sealed class ReleaseAsset { public string name; public string browser_download_url; }
    private sealed class InstalledFile { public string Destination; public string Backup; public bool Existed; }

    public static Task<string> InstallAsync(string installPath, bool replaceAvatar, bool spout,
        Action<string, float> progress, CancellationToken cancellationToken)
    {
        if (!replaceAvatar && !spout)
            throw new ArgumentException("インストールする項目を選択してください。");
        var repositories = new List<string>();
        if (replaceAvatar) repositories.Add("VMCReplaceAvatar");
        if (spout) repositories.Add("VMCSpout");
        return InstallReleasesAsync(installPath, repositories, null, "VMC Install Path", progress, cancellationToken);
    }

    public static Task<string> InstallWarudoAsync(string installPath,
        Action<string, float> progress, CancellationToken cancellationToken)
    {
        return InstallReleasesAsync(installPath, new List<string> { "ImitatedPhysics" },
            "ImitatedPhysics_for_Warudo", "Warudo Install Path", progress, cancellationToken);
    }

    private static async Task<string> InstallReleasesAsync(string installPath, List<string> repositories,
        string assetPrefix, string pathLabel, Action<string, float> progress, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath))
            throw new DirectoryNotFoundException("有効な " + pathLabel + " を指定してください。");
        string destinationRoot = Path.GetFullPath(installPath);
        string tempRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "PhysicsConverterInstall"));
        string work = Path.Combine(tempRoot, Guid.NewGuid().ToString("N"));
        string staging = Path.Combine(work, "files");
        string backups = Path.Combine(work, "backups");
        bool preserveBackup = false;
        var journal = new List<InstalledFile>();
        var createdDirectories = new List<string>();
        var installed = new List<string>();
        Directory.CreateDirectory(staging);
        try
        {
            for (int i = 0; i < repositories.Count; i++)
            {
                string repository = repositories[i];
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Invoke(repository + ": 最新リリースを取得しています…", i * 0.7f / repositories.Count);
                byte[] json = await Download("https://api.github.com/repos/Snow1226/" + repository + "/releases/latest", true, cancellationToken);
                var release = JsonUtility.FromJson<Release>(System.Text.Encoding.UTF8.GetString(json));
                ReleaseAsset zip = null;
                foreach (var asset in release?.assets ?? Array.Empty<ReleaseAsset>())
                {
                    if (asset != null && !string.IsNullOrEmpty(asset.name) && asset.name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                        (assetPrefix == null || asset.name.StartsWith(assetPrefix, StringComparison.Ordinal)))
                    {
                        if (zip != null)
                            throw new InvalidOperationException(repository + ": ZIPが複数あるため配布物を特定できません。");
                        zip = asset;
                    }
                }
                if (zip == null || string.IsNullOrEmpty(zip.browser_download_url))
                    throw new InvalidOperationException(repository + ": 最新リリースに対象ZIPがありません。");
                var uri = new Uri(zip.browser_download_url);
                if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com" ||
                    !uri.AbsolutePath.StartsWith("/Snow1226/" + repository + "/releases/download/", StringComparison.Ordinal))
                    throw new InvalidDataException("GitHubリリース以外のダウンロード先です。");
                progress?.Invoke(repository + ": " + zip.name + " をダウンロードしています…", (i + 0.3f) * 0.7f / repositories.Count);
                byte[] archive = await Download(zip.browser_download_url, false, cancellationToken);
                ExtractZip(archive, staging, cancellationToken);
                installed.Add(repository + " " + release.tag_name);
            }

            string[] files = Directory.GetFiles(staging, "*", SearchOption.AllDirectories);
            if (files.Length == 0)
                throw new InvalidDataException("ZIPにインストール対象ファイルがありません。");
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string relative = Path.GetRelativePath(staging, files[i]);
                    string destination = SafePath(destinationRoot, relative);
                    RejectLinkedPath(destinationRoot, destination);
                    if (Directory.Exists(destination))
                        throw new IOException("配置先に同名のフォルダーがあります: " + destination);
                    string parent = Path.GetDirectoryName(destination);
                    var missing = new Stack<string>();
                    for (string directory = parent; !Directory.Exists(directory); directory = Path.GetDirectoryName(directory))
                        missing.Push(directory);
                    while (missing.Count > 0)
                    {
                        string directory = missing.Pop();
                        Directory.CreateDirectory(directory);
                        createdDirectories.Add(directory);
                    }
                    string backup = SafePath(backups, relative);
                    bool existed = File.Exists(destination);
                    if (existed)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(backup));
                        File.Copy(destination, backup, true);
                    }
                    journal.Add(new InstalledFile { Destination = destination, Backup = backup, Existed = existed });
                    progress?.Invoke("インストール中: " + relative, 0.7f + 0.3f * i / files.Length);
                    File.Copy(files[i], destination, true);
                }
            }
            catch (Exception installError)
            {
                var rollbackErrors = new List<Exception>();
                for (int i = journal.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        var file = journal[i];
                        if (file.Existed) File.Copy(file.Backup, file.Destination, true);
                        else if (File.Exists(file.Destination)) File.Delete(file.Destination);
                    }
                    catch (Exception exception) { rollbackErrors.Add(exception); }
                }
                for (int i = createdDirectories.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        if (Directory.Exists(createdDirectories[i]) && Directory.GetFileSystemEntries(createdDirectories[i]).Length == 0)
                            Directory.Delete(createdDirectories[i]);
                    }
                    catch (Exception exception) { rollbackErrors.Add(exception); }
                }
                if (ElevatedInstallHelper.IsAccessDenied(installError))
                {
                    preserveBackup = rollbackErrors.Count > 0;
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!ElevatedInstallHelper.Confirm(destinationRoot))
                    {
                        if (preserveBackup)
                            throw new IOException("インストールを中止しました。一部の復元に失敗しています。バックアップ: " + backups, installError);
                        throw new OperationCanceledException("管理者権限での再試行をキャンセルしました。");
                    }
                    var recovery = new List<ElevatedInstallHelper.RecoveryFile>();
                    foreach (var file in journal)
                        recovery.Add(new ElevatedInstallHelper.RecoveryFile
                        {
                            relative = Path.GetRelativePath(destinationRoot, file.Destination),
                            backup = file.Existed ? Path.GetRelativePath(work, file.Backup) : null,
                            sha256 = file.Existed ? ElevatedInstallHelper.HashFile(file.Backup) : null,
                            existed = file.Existed
                        });
                    progress?.Invoke("管理者権限でファイルを配置しています…", 0.8f);
                    try
                    {
                        await ElevatedInstallHelper.InstallAsync(staging, destinationRoot, work, recovery.ToArray(), cancellationToken);
                        preserveBackup = false;
                    }
                    catch (ElevatedInstallHelper.PlacementException exception)
                    {
                        preserveBackup = exception.PreserveBackup;
                        throw;
                    }
                    catch (OperationCanceledException) when (preserveBackup)
                    {
                        throw new IOException("管理者権限での再試行を中止しました。復元用バックアップ: " + backups, installError);
                    }
                }
                else
                {
                    if (rollbackErrors.Count > 0)
                    {
                        preserveBackup = true;
                        throw new IOException("インストール失敗。一部のファイルを戻せませんでした。バックアップ: " + backups, installError);
                    }
                    throw;
                }
            }
            progress?.Invoke("インストール完了", 1f);
            return string.Join("\n", installed) + "\nインストール先: " + destinationRoot;
        }
        finally
        {
            string resolved = Path.GetFullPath(work);
            if (!preserveBackup && resolved.StartsWith(tempRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Directory.Exists(resolved))
            {
                try { Directory.Delete(resolved, true); }
                catch (Exception exception) { Debug.LogWarning("Physics Converter: 一時ファイルを削除できませんでした。" + exception.Message); }
            }
        }
    }

    private static async Task<byte[]> Download(string url, bool metadata, CancellationToken cancellationToken)
    {
        using (var request = UnityWebRequest.Get(url))
        {
            request.timeout = metadata ? 20 : 180;
            request.SetRequestHeader("User-Agent", "PhysicsConverter-UnityEditor");
            if (metadata) request.SetRequestHeader("Accept", "application/vnd.github+json");
            var completion = new TaskCompletionSource<bool>();
            var operation = request.SendWebRequest();
            operation.completed += _ => completion.TrySetResult(true);
            if (operation.isDone) completion.TrySetResult(true);
            using (cancellationToken.Register(request.Abort))
            {
                await completion.Task;
                cancellationToken.ThrowIfCancellationRequested();
                if (request.result != UnityWebRequest.Result.Success)
                    throw new IOException("ダウンロードに失敗しました: " + request.error + "\n" + url);
                return request.downloadHandler.data;
            }
        }
    }

    private static string SafePath(string root, string relative)
    {
        root = Path.GetFullPath(root);
        string rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        relative = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(relative)) throw new InvalidDataException("ZIPに絶対パスが含まれています。");
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("ZIPに展開先の外を指すパスが含まれています。");
        return path;
    }

    private static void RejectLinkedPath(string root, string destination)
    {
        root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (string path = destination; !string.Equals(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase); path = Path.GetDirectoryName(path))
        {
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("リンクを含むインストール先へは展開できません: " + path);
        }
    }

    private static void ExtractZip(byte[] bytes, string staging, CancellationToken cancellationToken)
    {
        using (var stream = new MemoryStream(bytes, false))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(entry.FullName)) continue;
                if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("ZIPにシンボリックリンクが含まれています。");
                string destination = SafePath(staging, entry.FullName);
                if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    Directory.CreateDirectory(destination);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    using (var input = entry.Open())
                    using (var output = File.Create(destination))
                        input.CopyTo(output);
                }
            }
        }
    }
}
