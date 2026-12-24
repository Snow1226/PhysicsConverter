using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Dynamics.Constraint.Components;

internal sealed class ScaleConstraintClipConverter
{
    private readonly GameObject root;
    private readonly List<string> warnings;
    private readonly Dictionary<string, string> paths = new Dictionary<string, string>();

    internal ScaleConstraintClipConverter(GameObject root, List<string> warnings)
    {
        this.root = root;
        this.warnings = warnings;
    }

    private static string MapProperty(string property)
    {
        switch (property)
        {
            case "m_Enabled": return "m_Enabled";
            case "IsActive": return "active";
            case "GlobalWeight": return "globalWeight";
            case "Locked": return "lockSettings";
            case "SmoothingFactor": return "smoothingFactor";
            case "SolveInLocalSpace": return "solveInLocalSpace";
            case "FreezeToWorld": return "freezeToWorld";
            case "RebakeOffsetsWhenUnfrozen": return "rebakeOffsetsWhenUnfrozen";
        }

        if (property.StartsWith("ScaleOffset.") || property.StartsWith("ScaleAtRest."))
            return "s" + property.Substring(1);

        var match = Regex.Match(property, @"^Sources\.source(\d+)\.Weight$");
        return match.Success ? $"sources.Array.data[{match.Groups[1].Value}].weight" : null;
    }

    // Unity resolves only the first component of a given type on an animation path.
    // Give a later scale constraint its own path while retaining its original driven transform.
    private string ResolvePath(string path)
    {
        if (paths.TryGetValue(path, out var mapped)) return mapped;
        var host = path.Length == 0 ? root.transform : root.transform.Find(path);
        if (!host) return paths[path] = null;
        var components = host.GetComponents<ImitatedConstraint>();
        var scale = System.Array.Find(components, c => c.kind == ImitatedConstraint.Kind.Scale);
        if (!scale) return paths[path] = null;
        if (components[0] == scale) return paths[path] = path;

        var child = new GameObject(GameObjectUtility.GetUniqueNameForSibling(host, "Imitated Scale Constraint"));
        Undo.RegisterCreatedObjectUndo(child, "Separate animated scale constraint");
        Undo.SetTransformParent(child.transform, host, "Parent animated scale constraint");
        child.transform.localPosition = Vector3.zero;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;
        var moved = Undo.AddComponent<ImitatedConstraint>(child);
        EditorUtility.CopySerialized(scale, moved);
        if (!moved.target) moved.target = host;
        Undo.DestroyObjectImmediate(scale);
        return paths[path] = AnimationUtility.CalculateTransformPath(child.transform, root.transform);
    }

    internal AnimationClip Convert(AnimationClip source, AnimatorController owner)
    {
        AnimationClip copy = null;
        foreach (var binding in AnimationUtility.GetCurveBindings(source))
        {
            if (binding.type != typeof(VRCScaleConstraint)) continue;
            var property = MapProperty(binding.propertyName);
            var path = property == null ? null : ResolvePath(binding.path);
            if (path == null)
            {
                warnings.Add($"VRCScaleConstraint のカーブを移行できません: {source.name} / {binding.path} / {binding.propertyName}");
                continue;
            }
            var replacement = EditorCurveBinding.FloatCurve(path, typeof(ImitatedConstraint), property);
            if (AnimationUtility.GetEditorCurve(source, replacement) != null)
            {
                warnings.Add($"既存の ImitatedConstraint カーブを優先しました: {source.name} / {path} / {property}");
                continue;
            }
            if (!copy)
            {
                copy = Object.Instantiate(source);
                copy.name = source.name;
                copy.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(copy, owner);
            }
            var curve = AnimationUtility.GetEditorCurve(source, binding);
            AnimationUtility.SetEditorCurve(copy, binding, null);
            AnimationUtility.SetEditorCurve(copy, replacement, curve);
        }
        if (!copy) return source;
        EditorUtility.SetDirty(copy);
        return copy;
    }
}