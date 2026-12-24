using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Contact.Components;

internal static class VrcContactConverter
{
    private const string Operation = "Convert VRC Contacts";

    internal static int Convert(GameObject root, List<string> warnings, out int bodyCount)
    {
        int count = 0;
        var animator = root.GetComponent<Animator>();
        foreach (var source in root.GetComponentsInChildren<ContactBase>(true))
        {
            var receiver = source as VRCContactReceiver;
            if (!receiver && !(source is VRCContactSender)) continue;
            if (source.rootTransform && !source.rootTransform.IsChildOf(root.transform))
                throw new InvalidOperationException($"{source.name}: Contact Root Transform が変換対象の外にあります。");

            var target = Undo.AddComponent<ImitatedContact>(source.gameObject);
            Undo.RecordObject(target, Operation);
            target.owner = root.transform;
            target.rootTransform = source.rootTransform;
            target.role = receiver ? ImitatedContact.Role.Receiver : ImitatedContact.Role.Sender;
            target.shapeType = (ImitatedContact.Shape)source.shapeType;
            target.radius = source.radius;
            target.height = source.height;
            target.size = source.size;
            target.position = source.position;
            target.rotation = source.rotation.eulerAngles;
            if (source.collisionTags != null) target.collisionTags.AddRange(source.collisionTags);
            if (receiver)
            {
                target.allowSelf = receiver.allowSelf;
                target.allowOthers = receiver.allowOthers;
                target.receiverType = (ImitatedContact.ReceiverType)receiver.receiverType;
                target.parameter = receiver.parameter;
                target.minVelocity = receiver.minVelocity;
                target.useFaceProximity = receiver.useFaceProximity;
                target.advancedParameters = (ImitatedContact.AdvancedParameter)receiver.advancedParameters;
                if (receiver.writeToMaterials)
                    warnings.Add($"{source.name}: Contact のシェーダー出力は移行されません。");
            }
            target.enabled = source.enabled;
            Undo.DestroyObjectImmediate(source);
            count++;
        }

        bodyCount = 0;
        var descriptor = root.GetComponent<VRCAvatarDescriptor>();
        if (!descriptor) return count;
        if (animator && animator.isHuman) descriptor.UpdateAutoColliders();

        int added = 0;
        void Add(VRCAvatarDescriptor.ColliderConfig config, string part)
        {
            var bone = config.transform;
            if (config.state == VRCAvatarDescriptor.ColliderConfig.State.Disabled || !bone ||
                !bone.IsChildOf(root.transform) || config.radius <= 0) return;
            foreach (var existing in bone.GetComponents<ImitatedContact>())
                if (existing.role == ImitatedContact.Role.Sender && existing.collisionTags.Contains(part))
                    return;

            var sender = Undo.AddComponent<ImitatedContact>(bone.gameObject);
            Undo.RecordObject(sender, Operation);
            sender.owner = root.transform;
            sender.role = ImitatedContact.Role.Sender;
            sender.shapeType = config.height > 0 ? ImitatedContact.Shape.Capsule : ImitatedContact.Shape.Sphere;
            sender.radius = config.radius;
            sender.height = config.height;
            sender.position = config.position;
            sender.rotation = config.rotation.eulerAngles;
            sender.collisionTags.Add(part);
            if (part != "Head" && part != "Torso")
                sender.collisionTags.Add(part.Substring(0, part.Length - 1));
            if (part.StartsWith("Finger", StringComparison.Ordinal))
            {
                sender.collisionTags.Add("Finger");
                sender.collisionTags.Add("Finger" + part[part.Length - 1]);
            }
            added++;
        }

        Add(descriptor.collider_head, "Head");
        Add(descriptor.collider_torso, "Torso");
        Add(descriptor.collider_handL, "HandL");
        Add(descriptor.collider_handR, "HandR");
        Add(descriptor.collider_footL, "FootL");
        Add(descriptor.collider_footR, "FootR");
        Add(descriptor.collider_fingerIndexL, "FingerIndexL");
        Add(descriptor.collider_fingerIndexR, "FingerIndexR");
        Add(descriptor.collider_fingerMiddleL, "FingerMiddleL");
        Add(descriptor.collider_fingerMiddleR, "FingerMiddleR");
        Add(descriptor.collider_fingerRingL, "FingerRingL");
        Add(descriptor.collider_fingerRingR, "FingerRingR");
        Add(descriptor.collider_fingerLittleL, "FingerLittleL");
        Add(descriptor.collider_fingerLittleR, "FingerLittleR");
        bodyCount = added;
        return count;
    }
}
