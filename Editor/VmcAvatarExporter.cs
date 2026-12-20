using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

internal static class VmcAvatarExporter
{
    private static string CreateMaterialsFolder(string avatarName)
    {
        // Match NDMF AssetSaver.FilterAssetName for the name passed to BuildContext.
        foreach (char invalid in Path.GetInvalidFileNameChars())
            avatarName = avatarName.Replace(invalid, '_');
        if (System.Text.RegularExpressions.Regex.IsMatch(avatarName, @"(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            avatarName = "_" + avatarName;

        avatarName = avatarName.Trim();
        if (string.IsNullOrEmpty(avatarName) || avatarName.StartsWith("."))
            avatarName = "Avatar";
        string bakedName = avatarName + "(Clone)";
        if (AssetDatabase.IsValidFolder($"Assets/ZZZ_GeneratedAssets/{bakedName}/_assets"))
            avatarName = bakedName;

        string folder = "Assets";
        foreach (var part in new[] { "ZZZ_GeneratedAssets", avatarName, "Materials" })
        {
            string path = folder + "/" + part;
            if (!AssetDatabase.IsValidFolder(path) &&
                string.IsNullOrEmpty(AssetDatabase.CreateFolder(folder, part)))
                throw new IOException($"フォルダを作成できませんでした: {path}");
            folder = path;
        }
        return folder;
    }

    private static void ReplaceParticleShaders(GameObject root, string avatarName)
    {
        string folder = null;
        var replacements = new Dictionary<Material, Material>();
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            var materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var original = materials[i];
                if (!original || !original.shader)
                    continue;
                string shaderName;
                switch (original.shader.name)
                {
                    case "Legacy Shaders/Particles/Additive":
                    case "Legacy/Particles/Additrive":
                        shaderName = "Legacy/Particles/AdditriveAlternative";
                        break;
                    case "Legacy Shaders/Particles/~Additive-Multiply":
                        shaderName = "Legacy/Particles/AdditiveMultiplyAlternative";
                        break;
                    case "Legacy Shaders/Particles/Additive (Soft)":
                        shaderName = "Legacy/Particles/AdditiveSoftAlternative";
                        break;
                    case "Legacy Shaders/Particles/Alpha Blended":
                        shaderName = "Legacy/Particles/AlphaBlendedAlternative";
                        break;
                    case "Legacy Shaders/Particles/Anim Alpha Blended":
                        shaderName = "Legacy/Particles/AnimAlphaBlendedAlternative";
                        break;
                    case "Legacy Shaders/Particles/Blend":
                        shaderName = "Legacy/Particles/BlendAlternative";
                        break;
                    case "Legacy Shaders/Particles/Multiply (Double)":
                        shaderName = "Legacy/Particles/MultiplyDoubleAlternative";
                        break;
                    case "Legacy Shaders/Particles/Alpha Blended Premultiply":
                        shaderName = "Legacy/Particles/AlphaBlendedPremultiplyAlternative";
                        break;
                    case "Legacy Shaders/Particles/VertexLit Blended":
                        shaderName = "Legacy/Particles/VertexLitBlendedAlternative";
                        break;
                    case "Particles/Standard Unlit":
                        shaderName = "Particles/Standard UnlitAlternative";
                        break;
                    default:
                        continue;
                }

                if (!replacements.TryGetValue(original, out var replacement))
                {
                    var alternative = Shader.Find(shaderName);
                    if (!alternative)
                        throw new InvalidOperationException($"Shader not found: {shaderName}");

                    // Both shaders use the same properties. Preserve shared references within the copy.
                    replacement = new Material(original) { shader = alternative, name = original.name };
                    replacement.CopyPropertiesFromMaterial(original);
                    folder ??= CreateMaterialsFolder(avatarName);
                    string fileName = original.name;
                    foreach (char invalid in Path.GetInvalidFileNameChars())
                        fileName = fileName.Replace(invalid, '_');
                    if (string.IsNullOrWhiteSpace(fileName) || fileName.StartsWith(".") || fileName.Length > 100)
                        fileName = $"Material_{replacements.Count}";
                    string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{fileName}.mat");
                    AssetDatabase.CreateAsset(replacement, path);
                    if (!AssetDatabase.Contains(replacement))
                    {
                        UnityEngine.Object.DestroyImmediate(replacement);
                        throw new IOException($"マテリアルを保存できませんでした: {path}");
                    }
                    replacements.Add(original, replacement);
                }
                materials[i] = replacement;
                changed = true;
            }
            if (!changed)
                continue;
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
            ReplaceParticleShaders(instance, avatar.name);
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
