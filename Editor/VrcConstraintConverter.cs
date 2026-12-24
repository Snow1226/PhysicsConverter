using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;

internal static class VrcConstraintConverter
{
    internal static bool HasConvertibleConstraints(GameObject root)
    {
        foreach (var component in root.GetComponentsInChildren<Behaviour>(true))
            if (component is VRCConstraintBase || IsUnityConstraint(component))
                return true;
        return false;
    }

    internal static int Convert(GameObject root, List<string> warnings)
    {
        var components = root.GetComponentsInChildren<Behaviour>(true);
        int order = 0;
        foreach (var component in components)
            if (component is ImitatedConstraint existing)
                order = Math.Max(order, existing.executionOrder + 1);

        int converted = 0;
        foreach (var component in components)
        {
            if (component is VRCConstraintBase source)
            {
                var target = source.TargetTransform ? source.TargetTransform : source.transform;
                if (!target.IsChildOf(root.transform))
                    throw new InvalidOperationException($"{source.name} のターゲットが複製の外にあります。両方を含む親を選んでください。");
                CopyVrcConstraint(source, target, order++);
            }
            else if (IsUnityConstraint(component))
            {
                CopyUnityConstraint(component, order++);
            }
            else
            {
                continue;
            }

            Undo.DestroyObjectImmediate(component);
            converted++;
        }

        if (converted > 0)
            warnings.Add("Constraint のアニメーション変換は Convert FX Animator が有効な場合の FX 内の VRCScaleConstraint に対応しています。他の Constraint 用カーブは移行されません。");
        return converted;
    }

    private static bool IsUnityConstraint(Behaviour component)
        => component is ParentConstraint || component is PositionConstraint || component is RotationConstraint ||
            component is ScaleConstraint || component is AimConstraint || component is LookAtConstraint;

    private static ImitatedConstraint AddReplacement(Behaviour source, Transform target, int order)
    {
        var copy = Undo.AddComponent<ImitatedConstraint>(source.gameObject);
        if (!copy)
            throw new InvalidOperationException($"{source.name} に ImitatedConstraint を追加できませんでした。");

        Undo.RecordObject(copy, "Copy Constraint settings");
        copy.target = target;
        copy.executionOrder = order;
        copy.enabled = source.enabled;
        return copy;
    }

    private static void CopyVrcConstraint(VRCConstraintBase source, Transform target, int order)
    {
        var copy = AddReplacement(source, target, order);
        copy.solveInLocalSpace = source.SolveInLocalSpace;
        copy.freezeToWorld = source.FreezeToWorld;
        copy.rebakeOffsetsWhenUnfrozen = source.RebakeOffsetsWhenUnfrozen;
        copy.smoothingFactor = source.SmoothingFactor;
        copy.weight = source.GlobalWeight;
        copy.locked = source.Locked;
        copy.constraintActive = source.IsActive;

        for (int i = 0; i < source.SourceCount; i++)
        {
            var entry = source.GetSource(i);
            copy.sources.Add(new ImitatedConstraint.Source
            {
                transform = entry.SourceTransform,
                weight = entry.Weight,
                positionOffset = entry.ParentPositionOffset,
                rotationOffset = entry.ParentRotationOffset
            });
        }

        switch (source)
        {
            case VRCParentConstraint parent:
                copy.kind = ImitatedConstraint.Kind.Parent;
                copy.positionAtRest = parent.PositionAtRest;
                copy.rotationAtRest = parent.RotationAtRest;
                copy.positionAxes = Axes(parent.AffectsPositionX, parent.AffectsPositionY, parent.AffectsPositionZ);
                copy.rotationAxes = Axes(parent.AffectsRotationX, parent.AffectsRotationY, parent.AffectsRotationZ);
                break;
            case VRCPositionConstraint position:
                copy.kind = ImitatedConstraint.Kind.Position;
                copy.positionAtRest = position.PositionAtRest;
                copy.positionOffset = position.PositionOffset;
                copy.positionAxes = Axes(position.AffectsPositionX, position.AffectsPositionY, position.AffectsPositionZ);
                break;
            case VRCRotationConstraint rotation:
                copy.kind = ImitatedConstraint.Kind.Rotation;
                copy.rotationAtRest = rotation.RotationAtRest;
                copy.rotationOffset = rotation.RotationOffset;
                copy.rotationAxes = Axes(rotation.AffectsRotationX, rotation.AffectsRotationY, rotation.AffectsRotationZ);
                break;
            case VRCScaleConstraint scale:
                copy.kind = ImitatedConstraint.Kind.Scale;
                copy.scaleAtRest = scale.ScaleAtRest;
                copy.scaleOffset = scale.ScaleOffset;
                copy.scaleAxes = Axes(scale.AffectsScaleX, scale.AffectsScaleY, scale.AffectsScaleZ);
                break;
            case VRCAimConstraint aim:
                copy.kind = ImitatedConstraint.Kind.Aim;
                copy.rotationAtRest = aim.RotationAtRest;
                copy.rotationOffset = aim.RotationOffset;
                copy.rotationAxes = Axes(aim.AffectsRotationX, aim.AffectsRotationY, aim.AffectsRotationZ);
                copy.aimAxis = aim.AimAxis;
                copy.upAxis = aim.UpAxis;
                copy.worldUpVector = aim.WorldUpVector;
                copy.worldUpObject = aim.WorldUpTransform;
                copy.worldUpType = (AimConstraint.WorldUpType)Enum.Parse(typeof(AimConstraint.WorldUpType), aim.WorldUp.ToString());
                break;
            case VRCLookAtConstraint lookAt:
                copy.kind = ImitatedConstraint.Kind.LookAt;
                copy.rotationAtRest = lookAt.RotationAtRest;
                copy.rotationOffset = lookAt.RotationOffset;
                copy.rotationAxes = Axis.X | Axis.Y | Axis.Z;
                copy.roll = lookAt.Roll;
                copy.useUpObject = lookAt.UseUpTransform;
                copy.worldUpObject = lookAt.WorldUpTransform;
                break;
            default: throw new NotSupportedException(source.GetType().Name);
        }
    }

    private static void CopyUnityConstraint(Behaviour component, int order)
    {
        var source = (IConstraint)component;
        var copy = AddReplacement(component, component.transform, order);
        copy.weight = source.weight;
        copy.locked = source.locked;
        copy.constraintActive = source.constraintActive;

        var parent = component as ParentConstraint;
        for (int i = 0; i < source.sourceCount; i++)
        {
            var entry = source.GetSource(i);
            copy.sources.Add(new ImitatedConstraint.Source
            {
                transform = entry.sourceTransform,
                weight = entry.weight,
                positionOffset = parent ? parent.GetTranslationOffset(i) : Vector3.zero,
                rotationOffset = parent ? parent.GetRotationOffset(i) : Vector3.zero
            });
        }

        switch (component)
        {
            case ParentConstraint value:
                copy.kind = ImitatedConstraint.Kind.Parent;
                copy.positionAtRest = value.translationAtRest;
                copy.rotationAtRest = value.rotationAtRest;
                copy.positionAxes = value.translationAxis;
                copy.rotationAxes = value.rotationAxis;
                break;
            case PositionConstraint value:
                copy.kind = ImitatedConstraint.Kind.Position;
                copy.positionAtRest = value.translationAtRest;
                copy.positionOffset = value.translationOffset;
                copy.positionAxes = value.translationAxis;
                break;
            case RotationConstraint value:
                copy.kind = ImitatedConstraint.Kind.Rotation;
                copy.rotationAtRest = value.rotationAtRest;
                copy.rotationOffset = value.rotationOffset;
                copy.rotationAxes = value.rotationAxis;
                break;
            case ScaleConstraint value:
                copy.kind = ImitatedConstraint.Kind.Scale;
                copy.useUnityScaleOffset = true;
                copy.scaleAtRest = value.scaleAtRest;
                copy.scaleOffset = value.scaleOffset;
                copy.scaleAxes = value.scalingAxis;
                break;
            case AimConstraint value:
                copy.kind = ImitatedConstraint.Kind.Aim;
                copy.rotationAtRest = value.rotationAtRest;
                copy.rotationOffset = value.rotationOffset;
                copy.rotationAxes = value.rotationAxis;
                copy.aimAxis = value.aimVector;
                copy.upAxis = value.upVector;
                copy.worldUpVector = value.worldUpVector;
                copy.worldUpObject = value.worldUpObject;
                copy.worldUpType = value.worldUpType;
                break;
            case LookAtConstraint value:
                copy.kind = ImitatedConstraint.Kind.LookAt;
                copy.rotationAtRest = value.rotationAtRest;
                copy.rotationOffset = value.rotationOffset;
                copy.rotationAxes = Axis.X | Axis.Y | Axis.Z;
                copy.roll = value.roll;
                copy.useUpObject = value.useUpObject;
                copy.worldUpObject = value.worldUpObject;
                break;
        }
    }

    private static Axis Axes(bool x, bool y, bool z)
    {
        return (x ? Axis.X : Axis.None) | (y ? Axis.Y : Axis.None) | (z ? Axis.Z : Axis.None);
    }
}