using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

internal static class AvatarHandColliderConverter
{
    public static void Add(GameObject root)
    {
        var descriptor = root.GetComponent<VRCAvatarDescriptor>();
        if (!descriptor)
            return;

        descriptor.UpdateAutoColliders();
        Add(descriptor.collider_handL, false, root.transform);
        Add(descriptor.collider_handR, false, root.transform);
        Add(descriptor.collider_fingerIndexL, true, root.transform);
        Add(descriptor.collider_fingerIndexR, true, root.transform);
        Add(descriptor.collider_fingerMiddleL, true, root.transform);
        Add(descriptor.collider_fingerMiddleR, true, root.transform);
        Add(descriptor.collider_fingerRingL, true, root.transform);
        Add(descriptor.collider_fingerRingR, true, root.transform);
        Add(descriptor.collider_fingerLittleL, true, root.transform);
        Add(descriptor.collider_fingerLittleR, true, root.transform);
    }

    private static void Add(VRCAvatarDescriptor.ColliderConfig config, bool finger, Transform avatarRoot)
    {
        var bone = config.transform;
        if (!bone || !bone.IsChildOf(avatarRoot) || config.state == VRCAvatarDescriptor.ColliderConfig.State.Disabled)
            return;

        float scale = VRCAvatarDescriptor.MaxScale(bone.lossyScale);
        if (scale <= 0f)
            return;
        float radius = Mathf.Max(0f, Mathf.Min(config.radius * scale, VRCAvatarDescriptor.COLLIDER_MAX_SIZE * 0.5f));
        Vector3 center;
        Quaternion rotation;
        float height;
        if (finger)
        {
            if (!bone.parent)
                return;
            var localPosition = bone.localPosition;
            var distalOffset = localPosition.normalized * Mathf.Max(0f, config.height - localPosition.magnitude);
            var start = bone.parent.position;
            var end = bone.TransformPoint(distalOffset);
            var delta = end - start;
            center = (start + end) * 0.5f;
            rotation = delta.sqrMagnitude > 1e-12f
                ? Quaternion.FromToRotation(Vector3.up, delta.normalized)
                : bone.rotation;
            height = delta.magnitude + radius * 2f;
        }
        else
        {
            center = bone.TransformPoint(config.position);
            rotation = bone.rotation * config.rotation;
            height = Mathf.Max(0f, Mathf.Min(config.height * scale, VRCAvatarDescriptor.COLLIDER_MAX_SIZE));
        }

        // ImitatedPhysics scales the capsule along its own axes rather than the SDK's max scale.
        // Convert the SDK's world-space geometry back to those axes to preserve the shape.
        Vector3 localAxis = bone.InverseTransformVector(rotation * Vector3.up).normalized;
        Quaternion localRotation = Quaternion.FromToRotation(Vector3.up, localAxis);
        float axisScale = bone.TransformVector(localRotation * Vector3.up).magnitude;
        float radiusScale = Mathf.Max(bone.TransformVector(localRotation * Vector3.right).magnitude,
            bone.TransformVector(localRotation * Vector3.forward).magnitude);
        if (axisScale <= 0f || radiusScale <= 0f)
            return;

        var collider = Undo.AddComponent<ImitatedPhysicsCollider>(bone.gameObject);
        Undo.RecordObject(collider, "Add Avatar Hand Collider");
        collider.rootTransform = bone;
        collider.shapeType = ImitatedPhysicsCollider.Shape.Capsule;
        collider.position = bone.InverseTransformPoint(center);
        collider.rotation = localRotation.eulerAngles;
        collider.radius = radius / radiusScale;
        collider.height = height / axisScale;
        collider.isAvatar = true;
    }
}
