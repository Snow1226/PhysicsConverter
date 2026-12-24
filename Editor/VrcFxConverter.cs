using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;

internal sealed class VrcFxConverter
{
    private static readonly Dictionary<Type, Type> Replacements = new Dictionary<Type, Type>
    {
        { typeof(VRCAnimatorPlayAudio), typeof(ImitatedAnimatorPlayAudio) },
        { typeof(VRCAnimatorFaceTrackingBlendshapesSet), typeof(ImitatedAnimatorFaceTrackingBlendshapesSet) },
        { typeof(VRCAnimatorLayerControl), typeof(ImitatedAnimatorLayerControl) },
        { typeof(VRCAnimatorLocomotionControl), typeof(ImitatedAnimatorLocomotionControl) },
        { typeof(VRCAnimatorTemporaryPoseSpace), typeof(ImitatedAnimatorTemporaryPoseSpace) },
        { typeof(VRCAnimatorTrackingControl), typeof(ImitatedAnimatorTrackingControl) },
        { typeof(VRCAvatarParameterDriver), typeof(ImitatedAvatarParameterDriver) },
        { typeof(VRCPlayableLayerControl), typeof(ImitatedPlayableLayerControl) },
    };

    private readonly string folder, assetName;
    private readonly List<Object> assets;
    private readonly Dictionary<Object, Object> copies = new Dictionary<Object, Object>();
    private AnimatorController controller;
    private readonly ScaleConstraintClipConverter scaleClips;

    internal VrcFxConverter(string folder, List<Object> assets, GameObject root, List<string> warnings,
        string assetName = "Imitated FX")
    {
        this.assetName = assetName;
        this.folder = folder;
        this.assets = assets;
        scaleClips = new ScaleConstraintClipConverter(root, warnings);
    }

    internal RuntimeAnimatorController Convert(RuntimeAnimatorController source)
    {
        if (source is AnimatorOverrideController wrapper)
        {
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            wrapper.GetOverrides(overrides);
            var result = new AnimatorOverrideController(Convert(wrapper.runtimeAnimatorController));
            for (int i = 0; i < overrides.Count; i++)
            {
                var pair = overrides[i];
                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(
                    (AnimationClip)CloneNode(pair.Key), pair.Value ? (AnimationClip)CloneNode(pair.Value) : null);
            }
            result.ApplyOverrides(overrides);
            Save(result, ".overrideController");
            return result;
        }
        if (!(source is AnimatorController original))
            throw new InvalidOperationException($"{assetName} の Animator Controller を取得できませんでした。");

        controller = new AnimatorController();
        Save(controller, ".controller");
        copies.Add(original, controller);
        CopyGraph(original, controller);
        controller.name = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(controller));
        return controller;
    }

    private void Save(Object asset, string extension)
    {
        string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + assetName + extension);
        AssetDatabase.CreateAsset(asset, path);
        if (!AssetDatabase.Contains(asset)) throw new InvalidOperationException("FX の保存に失敗しました: " + path);
        assets.Add(asset);
    }

    // Follow serialized links including synced-layer overrides, nested machines and transition destinations.
    // Keep unaffected clips and masks shared, including references into NDMF's combined asset file.
    private void CopyGraph(Object source, Object destination)
    {
        EditorUtility.CopySerialized(source, destination);
        using var serialized = new SerializedObject(destination);
        var property = serialized.GetIterator();
        while (property.Next(true))
        {
            if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
            var reference = property.objectReferenceValue;
            if (!reference) continue;
            var copy = CloneNode(reference);
            if (copy != reference) property.objectReferenceValue = copy;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(destination);
    }

    private Object CloneNode(Object source)
    {
        if (copies.TryGetValue(source, out var existing)) return existing;
        if (source is AnimationClip clip)
        {
            var converted = scaleClips.Convert(clip, controller);
            copies.Add(clip, converted);
            return converted;
        }
        Object copy;
        bool replace = Replacements.TryGetValue(source.GetType(), out var type);
        if (source is StateMachineBehaviour)
            copy = ScriptableObject.CreateInstance(type ?? source.GetType());
        else if (source is AnimatorStateMachine || source is AnimatorState ||
                 source is AnimatorTransitionBase || source is BlendTree)
            copy = (Object)Activator.CreateInstance(source.GetType());
        else return source;

        copies.Add(source, copy);
        AssetDatabase.AddObjectToAsset(copy, controller);
        if (replace)
        {
            // Matching serialized fields include nested driver operations and AudioClip references.
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), copy);
            copy.name = type.Name;
        }
        else CopyGraph(source, copy);
        copy.hideFlags = HideFlags.HideInHierarchy;
        EditorUtility.SetDirty(copy);
        return copy;
    }
}