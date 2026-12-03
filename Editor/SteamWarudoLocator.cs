using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
#if UNITY_EDITOR_WIN
using Microsoft.Win32;
#endif

internal static class SteamWarudoLocator
{
    private const string AppId = "2079120";
    private const string QuotedValue = "\"((?:\\\\.|[^\"\\\\])*)\"";

    public static bool TryFind(out string installPath, out string error)
    {
        installPath = null;
        error = null;
#if UNITY_EDITOR_WIN
        try
        {
            var roots = new List<string>();
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                AddRoot(roots, key?.GetValue("SteamPath") as string);
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var key = machine.OpenSubKey(@"Software\Valve\Steam"))
                    AddRoot(roots, key?.GetValue("InstallPath") as string);
            }
            AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            installPath = FindInSteamRoots(roots);
            if (!string.IsNullOrEmpty(installPath))
                return true;
            error = "Steam版Warudoが見つかりませんでした。参照ボタンで選択してください。";
        }
        catch (Exception exception)
        {
            error = "Warudoの自動検出に失敗しました。" + exception.Message;
        }
#else
        error = "自動検出はWindows版Steamに対応しています。";
#endif
        return false;
    }

    internal static string FindInSteamRoots(IEnumerable<string> steamRoots)
    {
        var libraries = new List<string>();
        foreach (var root in steamRoots)
        {
            AddRoot(libraries, root);
            foreach (string file in new[] { "steamapps/libraryfolders.vdf", "config/libraryfolders.vdf" })
            {
                string content = ReadText(Path.Combine(root, file));
                if (content == null) continue;
                // Modern libraries use "path"; legacy libraries store a path directly under a numeric key.
                string pattern = "\"(?:path|[0-9]+)\"\\s*" + QuotedValue;
                foreach (Match match in Regex.Matches(content, pattern, RegexOptions.IgnoreCase))
                    AddRoot(libraries, Unescape(match.Groups[1].Value));
            }
        }
        foreach (var library in libraries)
        {
            string manifest = ReadText(Path.Combine(library, "steamapps/appmanifest_" + AppId + ".acf"));
            if (manifest != null)
            {
                var match = Regex.Match(manifest, "\"installdir\"\\s*" + QuotedValue, RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    string directory = Unescape(match.Groups[1].Value);
                    string candidate = ResolveInstallDirectory(library, directory);
                    if (IsWarudo(candidate)) return candidate;
                }
            }
            string fallback = ResolveInstallDirectory(library, "Warudo");
            if (IsWarudo(fallback)) return fallback;
        }
        return null;
    }

    private static string ResolveInstallDirectory(string library, string directory)
    {
        try
        {
            if (string.IsNullOrEmpty(directory) || Path.IsPathRooted(directory)) return null;
            string common = Path.GetFullPath(Path.Combine(library, "steamapps/common"));
            string path = Path.GetFullPath(Path.Combine(common, directory));
            return path.StartsWith(common + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? path : null;
        }
        catch (ArgumentException) { return null; }
    }

    private static bool IsWarudo(string path)
    {
        return !string.IsNullOrEmpty(path) && File.Exists(Path.Combine(path, "Warudo.exe")) &&
            Directory.Exists(Path.Combine(path, "Warudo_Data"));
    }

    private static void AddRoot(List<string> roots, string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return;
        try
        {
            path = Path.GetFullPath(path);
            if (!Directory.Exists(path)) return;
            if (!roots.Exists(root => string.Equals(root, path, StringComparison.OrdinalIgnoreCase))) roots.Add(path);
        }
        catch (ArgumentException) { }
    }

    private static string ReadText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string Unescape(string value)
    {
        return value.Replace("\\\\", "\\").Replace("\\\"", "\"");
    }
}
