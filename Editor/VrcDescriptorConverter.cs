using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Menu = ImitatedExpressionsMenu;
using Parameters = ImitatedExpressionParameters;
using Layer = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType;

internal sealed class VrcDescriptorConverter
{
    private const string GeneratedRoot = "Assets/ZZZ_GeneratedAssets";
    private readonly Dictionary<string, DateTime> previousFolders;
    private readonly Dictionary<VRCExpressionsMenu, Menu> menus = new Dictionary<VRCExpressionsMenu, Menu>();
    private readonly List<UnityEngine.Object> assets = new List<UnityEngine.Object>();
    private string folder;

    // Unity can reuse the GUID of a folder deleted and recreated during a repeated bake.
    internal VrcDescriptorConverter(bool bake)
    {
        if (!bake) return;
        previousFolders = new Dictionary<string, DateTime>();
        if (AssetDatabase.IsValidFolder(GeneratedRoot))
            foreach (var path in AssetDatabase.GetSubFolders(GeneratedRoot))
                previousFolders[path] = BakeTimestamp(path);
    }

    private static DateTime BakeTimestamp(string path) =>
        File.GetLastWriteTimeUtc(path + "/_assets/assets.asset");

    private string OutputFolder(VRCAvatarDescriptor source)
    {
        if (previousFolders != null)
        {
            var folders = AssetDatabase.GetSubFolders(GeneratedRoot)
                .Where(p => AssetDatabase.IsValidFolder(p + "/_assets")).ToArray();
            var changed = folders.Where(p => !previousFolders.TryGetValue(p, out var old) ||
                BakeTimestamp(p) != old).ToArray();
            if (changed.Length == 1) return changed[0];

            // Resolve ambiguous timestamps from the baked assets, not the avatar display name.
            var paths = new List<string>();
            void Include(UnityEngine.Object asset)
            {
                if (asset) paths.Add(AssetDatabase.GetAssetPath(asset));
            }
            Include(source.expressionsMenu);
            Include(source.expressionParameters);
            if (source.baseAnimationLayers != null)
                foreach (var layer in source.baseAnimationLayers) Include(layer.animatorController);
            var matches = (changed.Length == 0 ? folders : changed)
                .Where(p => paths.Any(path => path.StartsWith(p + "/_assets/", StringComparison.Ordinal))).ToArray();
            if (matches.Length == 1) return matches[0];
            throw new InvalidOperationException("BakeAvatar の生成先を特定できないため、表情アセットの保存を中止しました。");
        }


        // No bake: never reuse a previous NDMF folder, since a future bake could delete it.
        if (!AssetDatabase.IsValidFolder(GeneratedRoot))
            AssetDatabase.CreateFolder("Assets", "ZZZ_GeneratedAssets");
        string name = SafeName(source.name) + " - Expressions";
        string guid = AssetDatabase.CreateFolder(GeneratedRoot, name);
        if (string.IsNullOrEmpty(guid)) throw new IOException("表情アセット用のフォルダを作成できませんでした。");
        return AssetDatabase.GUIDToAssetPath(guid);
    }

    private static string SafeName(string name)
    {
        foreach (char ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
        return name.Trim().TrimEnd('.');
    }

    private T Create<T>(string name) where T : ScriptableObject
    {
        var asset = ScriptableObject.CreateInstance<T>();
        var path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + SafeName(name) + ".asset");
        AssetDatabase.CreateAsset(asset, path);
        if (!AssetDatabase.Contains(asset)) throw new IOException("アセットの作成に失敗しました: " + path);
        assets.Add(asset);
        return asset;
    }

    internal void Rollback()
    {
        // Only remove files created by this conversion, never the NDMF folder or source assets.
        foreach (var asset in assets)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            if (!string.IsNullOrEmpty(path) && AssetDatabase.LoadMainAssetAtPath(path) == asset)
                AssetDatabase.DeleteAsset(path);
        }
    }

    internal void Convert(VRCAvatarDescriptor source, List<string> warnings)
    {
        var root = source.gameObject;
        if (source.expressionsMenu || source.expressionParameters)
            folder = OutputFolder(source);

        var target = root.GetComponent<ImitatedDescriptor>();
        if (!target) target = Undo.AddComponent<ImitatedDescriptor>(root);
        Undo.RecordObject(target, "Convert Avatar Descriptor");
        target.enabled = source.enabled;
        target.locomotion = target.additive = target.gesture = target.action = target.fx = null;
        if (source.baseAnimationLayers != null)
            foreach (var layer in source.baseAnimationLayers)
            {
                if (layer.isDefault) continue;
                switch (layer.type)
                {
                    case Layer.Base: target.locomotion = layer.animatorController; break;
                    case Layer.Additive: target.additive = layer.animatorController; break;
                    case Layer.Gesture: target.gesture = layer.animatorController; break;
                    case Layer.Action: target.action = layer.animatorController; break;
                    case Layer.FX: target.fx = layer.animatorController; break;
                }
            }

        folder ??= OutputFolder(source);
        target.locomotion = SaveLocomotion(target.locomotion, root, warnings);

        if (target.fx)
        {
            folder ??= OutputFolder(source);
            var original = target.fx;
            target.fx = new VrcFxConverter(folder, assets, root, warnings).Convert(original);
            // Avoid playing both the original and the converted FX as an overlay.
            var animator = root.GetComponent<Animator>();
            if (animator && animator.runtimeAnimatorController == original)
            {
                Undo.RecordObject(animator, "Replace FX Controller");
                animator.runtimeAnimatorController = target.fx;
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            }
        }

        target.expressionParameters = CopyParameters(source.expressionParameters);
        target.expressionsMenu = CopyMenu(source.expressionsMenu);
        foreach (var asset in assets) EditorUtility.SetDirty(asset);
        foreach (var asset in assets) AssetDatabase.SaveAssetIfDirty(asset);
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }

    private RuntimeAnimatorController SaveLocomotion(RuntimeAnimatorController source, GameObject root, List<string> warnings)
    {
        // A baked descriptor can omit Base entirely or leave its controller unset.
        if (!source)
        {
            const string defaultBase = "4e4e1a372a526074884b7311d6fc686b";
            source = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AssetDatabase.GUIDToAssetPath(defaultBase));
            if (!source)
                throw new InvalidOperationException("Base が空で SDK 標準の Locomotion も見つかりません。");
        }

        var result = new VrcFxConverter(folder, assets, root, warnings, "Imitated Locomotion").Convert(source);
        var controller = result;
        while (controller is AnimatorOverrideController wrapper)
            controller = wrapper.runtimeAnimatorController;
        var path = AssetDatabase.GetAssetPath(controller);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssetIfDirty(controller);
        if (!path.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path) || AssetDatabase.LoadMainAssetAtPath(path) != controller)
            throw new IOException("Locomotion Controller の保存を確認できませんでした: " + path);
        return result;
    }

    private Parameters CopyParameters(VRCExpressionParameters source)
    {
        if (!source) return null;
        var target = Create<Parameters>("Imitated Parameters - " + source.name);
        target.parameters = (source.parameters ?? Array.Empty<VRCExpressionParameters.Parameter>())
            .Where(p => p != null).Select(p => new Parameters.Parameter
            {
                name = p.name,
                valueType = Enum.Parse<Parameters.ValueType>(p.valueType.ToString()),
                defaultValue = p.defaultValue,
                saved = p.saved,
                networkSynced = p.networkSynced,
                bitWidth = p.bitWidth,
                flippedRepresentation = p.flippedRepresentation,
                useCustomLerpDuration = p.useCustomLerpDuration,
                customLerpDuration = p.customLerpDuration
            }).ToArray();
        return target;
    }

    private Menu CopyMenu(VRCExpressionsMenu source)
    {
        if (!source) return null;
        if (menus.TryGetValue(source, out var existing)) return existing;
        var target = Create<Menu>("Imitated Menu - " + source.name);
        // Register before descending so shared submenus and links back to the root stay intact.
        menus.Add(source, target);
        if (source.controls == null) return target;
        foreach (var c in source.controls)
        {
            if (c == null) continue;
            target.controls.Add(new Menu.Control
            {
                name = c.name,
                icon = c.icon,
                // SDK control IDs are not sequential (101, 102, ... 201, ...).
                type = Enum.Parse<Menu.Control.ControlType>(c.type.ToString()),
                parameter = new Menu.Control.Parameter { name = c.parameter?.name },
                value = c.value,
                subMenu = CopyMenu(c.subMenu),
                subParameters = c.subParameters?.Select(p => new Menu.Control.Parameter { name = p?.name }).ToArray()
                    ?? Array.Empty<Menu.Control.Parameter>(),
                labels = c.labels?.Select(l => new Menu.Control.Label { name = l.name, icon = l.icon }).ToArray()
                    ?? Array.Empty<Menu.Control.Label>()
            });
        }
        return target;
    }
}