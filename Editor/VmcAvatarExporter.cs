using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

internal static class VmcAvatarExporter
{
    // A prefab loses references to in-memory materials. Persist only export copies.
    private static void SaveTemporaryMaterials(GameObject instance, string assetFolder)
    {
        var saved = new Dictionary<Material, Material>();
        foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            var materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var source = materials[i];
                if (!source || EditorUtility.IsPersistent(source))
                    continue;

                if (!saved.TryGetValue(source, out var asset))
                {
                    asset = new Material(source) { name = source.name };
                    string fileName = source.name;
                    foreach (char invalid in Path.GetInvalidFileNameChars())
                        fileName = fileName.Replace(invalid, '_');
                    if (string.IsNullOrWhiteSpace(fileName) || fileName.StartsWith(".") || fileName.Length > 100)
                        fileName = $"Material_{saved.Count}";
                    string path = AssetDatabase.GenerateUniqueAssetPath($"{assetFolder}/{fileName}.mat");
                    AssetDatabase.CreateAsset(asset, path);
                    if (!AssetDatabase.Contains(asset))
                    {
                        UnityEngine.Object.DestroyImmediate(asset);
                        throw new IOException($"マテリアルを保存できませんでした: {source.name}");
                    }
                    saved.Add(source, asset);
                }
                materials[i] = asset;
                changed = true;
            }
            if (changed)
                renderer.sharedMaterials = materials;
        }
    }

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
            SaveTemporaryMaterials(instance, assetFolder);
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
