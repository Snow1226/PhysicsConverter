using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

public static class PhysBoneConverter
{
    public sealed class Result
    {
        public GameObject Root { get; }
        public int BoneCount { get; }
        public int ColliderCount { get; }
        public int ConstraintCount { get; }
        public int ContactCount { get; }
        public int BodySenderCount { get; }
        public int SpatialAudioCount { get; }
        public IReadOnlyList<string> Warnings { get; }

        internal Result(GameObject root, int bones, int colliders, int constraints, int contacts, int bodySenders, int spatialAudio, List<string> warnings)
        {
            Root = root;
            BoneCount = bones;
            ColliderCount = colliders;
            ConstraintCount = constraints;
            ContactCount = contacts;
            BodySenderCount = bodySenders;
            SpatialAudioCount = spatialAudio;
            Warnings = warnings.AsReadOnly();
        }
    }

    private static int ConvertSpatialAudio(GameObject root)
    {
        var sources = root.GetComponentsInChildren<VRC.SDKBase.VRC_SpatialAudioSource>(true);
        foreach (var source in sources)
        {
            var target = source.GetComponent<ImitatedSpatialAudioSource>();
            if (!target) target = Undo.AddComponent<ImitatedSpatialAudioSource>(source.gameObject);
            Undo.RecordObject(target, "Convert Spatial Audio Source");
            target.Gain = source.Gain;
            target.Far = source.Far;
            target.Near = source.Near;
            target.VolumetricRadius = source.VolumetricRadius;
            target.EnableSpatialization = source.EnableSpatialization;
            target.UseAudioSourceVolumeCurve = source.UseAudioSourceVolumeCurve;
            target.enabled = source.enabled;
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            Undo.DestroyObjectImmediate(source);
        }
        return sources.Length;
    }

    public static Result ConvertCopy(GameObject source, Func<GameObject, GameObject> prepareCopy = null, Action<GameObject> finishCopy = null,
        bool convertContacts = false, bool convertDescriptor = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Edit Mode で実行してください。");
        if (!source || EditorUtility.IsPersistent(source) || !source.scene.IsValid() || !source.scene.isLoaded)
            throw new ArgumentException("開いているシーンから変換対象を選んでください。", nameof(source));

        var descriptorConverter = convertDescriptor ? new VrcDescriptorConverter(prepareCopy != null) : null;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        const string operation = "Convert PhysBones to Imitated Physics";
        Undo.SetCurrentGroupName(operation);

        try
        {
            var copy = UnityEngine.Object.Instantiate(source, source.transform.parent, false);
            Undo.RegisterCreatedObjectUndo(copy, operation);
            if (copy.scene != source.scene)
                SceneManager.MoveGameObjectToScene(copy, source.scene);
            Undo.RecordObject(copy, operation);
            Undo.RecordObject(copy.transform, operation);
            copy.name = source.name + " (Convert)";
            copy.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
            copy.SetActive(true);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;

            if (prepareCopy != null)
            {
                var prepared = prepareCopy(copy);
                if (!prepared)
                    throw new InvalidOperationException("BakeAvatar の結果がありません。");
                if (prepared != copy)
                {
                    Undo.RegisterCreatedObjectUndo(prepared, operation);
                    var parent = copy.transform.parent;
                    int siblingIndex = copy.transform.GetSiblingIndex();
                    var scale = copy.transform.localScale;
                    string copyName = copy.name;
                    prepared.transform.SetParent(null, true);
                    if (prepared.scene != copy.scene)
                        SceneManager.MoveGameObjectToScene(prepared, copy.scene);
                    prepared.transform.SetParent(parent, false);
                    prepared.transform.localScale = scale;
                    prepared.name = copyName;
                    Undo.DestroyObjectImmediate(copy);
                    copy = prepared;
                    copy.transform.SetSiblingIndex(siblingIndex);
                }
                copy.SetActive(true);
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
            }

            var sourceBones = copy.GetComponentsInChildren<VRCPhysBone>(true);
            var sourceColliders = copy.GetComponentsInChildren<VRCPhysBoneCollider>(true);
            var colliderSet = new HashSet<VRCPhysBoneColliderBase>(sourceColliders);
            foreach (var bone in sourceBones)
            {
                if (bone.colliders == null)
                    continue;
                foreach (var collider in bone.colliders)
                {
                    if (collider && !colliderSet.Contains(collider))
                        throw new InvalidOperationException(
                            $"{bone.name} が対象外のコライダー {collider.name} を参照しています。両方を含む親を選んでください。");
                }
            }
    
            var warnings = new List<string>();
            foreach (var collider in sourceColliders)
            {
                if (collider.globalCollision != VRCPhysBoneBase.AdvancedBool.False)
                    warnings.Add($"{collider.name} のグローバル衝突は移行されません。個別のコライダー参照は移行します。");
            }


            var colliders = copy.GetComponentsInChildren<VRCPhysBoneCollider>(true);
            var bones = copy.GetComponentsInChildren<VRCPhysBone>(true);
            var replacements = new Dictionary<VRCPhysBoneColliderBase, ImitatedPhysicsCollider>();

            foreach (var old in colliders)
            {
                var replacement = Undo.AddComponent<ImitatedPhysicsCollider>(old.gameObject);
                Undo.RecordObject(replacement, operation);
                CopyCollider(old, replacement);
                replacements.Add(old, replacement);
            }
            foreach (var old in bones)
            {
                var replacement = Undo.AddComponent<ImitatedPhysics>(old.gameObject);
                Undo.RecordObject(replacement, operation);
                CopyBone(old, replacement, replacements);
            }
            foreach (var old in bones)
                Undo.DestroyObjectImmediate(old);
            foreach (var old in colliders)
                Undo.DestroyObjectImmediate(old);

            int constraints = VrcConstraintConverter.Convert(copy, warnings);
            int bodySenders = 0;
            int contacts = convertContacts ? VrcContactConverter.Convert(copy, warnings, out bodySenders) : 0;
            // Convert FX Animator also covers audio sources added during BakeAvatar.
            int spatialAudio = convertDescriptor ? ConvertSpatialAudio(copy) : 0;
            var descriptor = convertDescriptor ? copy.GetComponent<VRCAvatarDescriptor>() : null;
            if (descriptor) descriptorConverter.Convert(descriptor, warnings);
            if (!descriptor && bones.Length == 0 && colliders.Length == 0 && constraints == 0 && contacts == 0 && bodySenders == 0 && spatialAudio == 0)
            {
                if (warnings.Count == 0)
                    warnings.Add("対象の階層に変換できるコンポーネントがありません。Convert Option を確認してください。");
                throw new InvalidOperationException(string.Join("\n", warnings));
            }

            ImitatedColliderArmatureBinding.Refresh(copy.transform);
            // Hand colliders still need the VRC descriptor until the completion callback runs.
            finishCopy?.Invoke(copy);
            if (descriptor) Undo.DestroyObjectImmediate(descriptor);
            Undo.FlushUndoRecordObjects();
            EditorSceneManager.MarkSceneDirty(copy.scene);
            Undo.CollapseUndoOperations(group);
            return new Result(copy, bones.Length, colliders.Length, constraints, contacts, bodySenders, spatialAudio, warnings);
        }
        catch
        {
            descriptorConverter?.Rollback();
            Undo.RevertAllDownToGroup(group);
            throw;
        }
    }

    private static void CopyCollider(VRCPhysBoneCollider source, ImitatedPhysicsCollider target)
    {
        target.rootTransform = source.rootTransform;
        target.shapeType = ConvertEnum<ImitatedPhysicsCollider.Shape>(source.shapeType);
        target.radius = source.radius;
        target.height = source.height;
        target.position = source.position;
        target.rotation = source.rotation.eulerAngles;
        target.insideBounds = source.insideBounds;
        target.bonesAsSphere = source.bonesAsSpheres;
        target.enabled = source.enabled;
    }

    private static void CopyBone(VRCPhysBone source, ImitatedPhysics target,
        Dictionary<VRCPhysBoneColliderBase, ImitatedPhysicsCollider> replacements)
    {
        target.version = ConvertEnum<ImitatedPhysics.PhysBoneVersion>(source.version.ToString().Replace("Version_", "Version"));
        target.rootTransform = source.rootTransform;
        target.ignoreTransforms = source.ignoreTransforms == null
            ? new List<Transform>() : new List<Transform>(source.ignoreTransforms);
        target.ignoreOtherPhysBones = source.ignoreOtherPhysBones;
        target.endpointPosition = source.endpointPosition;
        target.multiChildType = ConvertEnum<ImitatedPhysics.MultiChildType>(source.multiChildType);
        target.integrationType = ConvertEnum<ImitatedPhysics.IntegrationType>(source.integrationType);
        target.pull = source.pull;
        target.pullCurve = CopyCurve(source.pullCurve);
        target.spring = target.momentum = source.spring;
        target.springCurve = CopyCurve(source.springCurve);
        target.momentumCurve = CopyCurve(source.springCurve);
        target.stiffness = source.stiffness;
        target.stiffnessCurve = CopyCurve(source.stiffnessCurve);
        target.gravity = source.gravity;
        target.gravityCurve = CopyCurve(source.gravityCurve);
        target.gravityFalloff = source.gravityFalloff;
        target.gravityFalloffCurve = CopyCurve(source.gravityFalloffCurve);
        target.immobileType = ConvertEnum<ImitatedPhysics.ImmobileType>(source.immobileType);
        target.immobile = source.immobile;
        target.immobileCurve = CopyCurve(source.immobileCurve);

        target.limitType = ConvertEnum<ImitatedPhysics.LimitType>(source.limitType);
        target.maxAngle = target.maxPitch = source.maxAngleX;
        target.maxAngleCurve = CopyCurve(source.maxAngleXCurve);
        target.maxPitchCurve = CopyCurve(source.maxAngleXCurve);
        target.maxYaw = source.maxAngleZ;
        target.maxYawCurve = CopyCurve(source.maxAngleZCurve);
        target.limitRotation = source.limitRotation;
        target.limitRotationXCurve = CopyCurve(source.limitRotationXCurve);
        target.limitRotationYCurve = CopyCurve(source.limitRotationYCurve);
        target.limitRotationZCurve = CopyCurve(source.limitRotationZCurve);

        target.radius = source.radius;
        target.radiusCurve = CopyCurve(source.radiusCurve);
        target.allowCollision = ConvertEnum<ImitatedPhysics.Permission>(source.allowCollision);
        target.collisionFilter = ConvertSources(source.collisionFilter.contentTypes);
        target.avatarCollisionFilter = ConvertPlayers(source.collisionFilter);
        if (source.colliders != null)
        {
            foreach (var collider in source.colliders)
                target.colliders.Add(collider ? replacements[collider] : null);
        }

        target.stretchMotion = source.stretchMotion;
        target.stretchMotionCurve = CopyCurve(source.stretchMotionCurve);
        target.maxStretch = source.maxStretch;
        target.maxStretchCurve = CopyCurve(source.maxStretchCurve);
        target.maxSquish = source.maxSquish;
        target.maxSquishCurve = CopyCurve(source.maxSquishCurve);

        target.allowGrabbing = ConvertEnum<ImitatedPhysics.Permission>(source.allowGrabbing);
        target.allowPosing = ConvertEnum<ImitatedPhysics.Permission>(source.allowPosing);
        target.grabMovement = source.grabMovement;
        target.snapToHand = source.snapToHand;
        target.showGizmos = source.showGizmos;
        target.boneOpacity = source.boneOpacity;
        target.limitOpacity = source.limitOpacity;
        target.enabled = source.enabled;
    }

    private static T ConvertEnum<T>(object value) where T : struct, Enum
    {
        if (Enum.TryParse<T>(value.ToString(), out var converted) && Enum.IsDefined(typeof(T), converted))
            return converted;
        throw new NotSupportedException($"{typeof(T).Name} の値 {value} は変換できません。");
    }

    private static ImitatedPhysics.Players ConvertPlayers(VRCPhysBoneBase.PermissionFilter filter)
    {
        return (filter.allowSelf ? ImitatedPhysics.Players.Self : ImitatedPhysics.Players.None)
             | (filter.allowOthers ? ImitatedPhysics.Players.Others : ImitatedPhysics.Players.None);
    }

    private static ImitatedPhysics.Sources ConvertSources(DynamicsUsageFlags flags)
    {
        if (flags == DynamicsUsageFlags.Everything)
            return ImitatedPhysics.Sources.All;
        return ((flags & DynamicsUsageFlags.Avatar) != 0 ? ImitatedPhysics.Sources.Avatar : ImitatedPhysics.Sources.None)
             | ((flags & DynamicsUsageFlags.World) != 0 ? ImitatedPhysics.Sources.World : ImitatedPhysics.Sources.None);
    }

    private static AnimationCurve CopyCurve(AnimationCurve curve)
    {
        if (curve == null)
            return null;
        return new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
    }
}