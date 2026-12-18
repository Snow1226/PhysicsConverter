using System;
using System.IO;
using UnityEditor;
using UnityEngine;

internal static class VmcAvatarExporter
{
    public static void Save(GameObject avatar, string destination)
    {
        if (!avatar)
            throw new ArgumentException("Target Avatar を指定してください。", nameof(avatar));
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Edit Mode で実行してください。");
        if (string.IsNullOrEmpty(destination))
            throw new ArgumentException("保存先を指定してください。", nameof(destination));

        destination = Path.GetFullPath(destination);
        string id = Guid.NewGuid().ToString("N");
        string assetFolder = "Assets/__PhysicsConverterExport_" + id;
        string buildRoot = Path.GetFullPath(Path.Combine(Application.temporaryCachePath, "PhysicsConverterExport"));
        string buildFolder = Path.Combine(buildRoot, id);
        GameObject instance = null;
        try
        {
            EditorUtility.DisplayProgressBar("Export for VMC Mod", "Avatar のPrefabを作成しています…", 0.1f);
            instance = UnityEngine.Object.Instantiate(avatar);
            instance.name = avatar.name;
            var animator = instance.GetComponent<Animator>();
            if (animator)
                animator.runtimeAnimatorController = null;

            string folderGuid = AssetDatabase.CreateFolder("Assets", "__PhysicsConverterExport_" + id);
            if (string.IsNullOrEmpty(folderGuid))
                throw new IOException("一時Prefab用フォルダーを作成できませんでした。");
            string prefabName = avatar.name;
            foreach (char invalid in Path.GetInvalidFileNameChars())
                prefabName = prefabName.Replace(invalid, '_');
            if (string.IsNullOrWhiteSpace(prefabName))
                prefabName = "Avatar";
            string prefabPath = assetFolder + "/" + prefabName + ".prefab";
            if (!PrefabUtility.SaveAsPrefabAsset(instance, prefabPath))
                throw new IOException("Avatar のPrefabを保存できませんでした。");

            Directory.CreateDirectory(buildFolder);
            string bundleName = Path.GetFileName(destination).ToLowerInvariant();
            var build = new AssetBundleBuild
            {
                assetBundleName = bundleName,
                assetNames = new[] { prefabPath }
            };
            EditorUtility.DisplayProgressBar("Export for VMC Mod", "AssetBundleをビルドしています…", 0.4f);
            var manifest = BuildPipeline.BuildAssetBundles(buildFolder, new[] { build },
                BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows);
            string bundlePath = Path.Combine(buildFolder, bundleName);
            if (!manifest || !File.Exists(bundlePath))
                throw new IOException("Avatar のAssetBundleビルドに失敗しました。Consoleを確認してください。");

            EditorUtility.DisplayProgressBar("Export for VMC Mod", "ファイルを保存しています…", 0.95f);
            File.Copy(bundlePath, destination, true);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (instance)
                UnityEngine.Object.DestroyImmediate(instance);
            if (AssetDatabase.IsValidFolder(assetFolder))
                AssetDatabase.DeleteAsset(assetFolder);
            string resolvedBuildFolder = Path.GetFullPath(buildFolder);
            if (resolvedBuildFolder.StartsWith(buildRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(resolvedBuildFolder))
                Directory.Delete(resolvedBuildFolder, true);
        }
    }
}
