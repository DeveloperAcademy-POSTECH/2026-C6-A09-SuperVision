#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace SuperVision.VirtualGloves
{
    public sealed class VirtualGloveRig : MonoBehaviour
    {
        JointToTransformReference[] bones;
        Pose[] rest;
        StableGlovePose stablePose;
        GloveFingerAdjustment fingerAdjustment;
        Renderer[] renderers;
        Material material;
        public bool Visible { get; private set; }
        // Read after Apply: includes amplification, authored proportions and finger adjustment.
        // This is presentation data only; never feed it back into measurement or grip input.
        public bool TryGetRenderedJoint(XRHandJointID joint, out Pose pose)
        {
            pose = default;
            if (!Visible || !isActiveAndEnabled || bones == null) return false;
            foreach (var bone in bones)
                if (bone.xrHandJointID == joint && bone.jointTransform != null) {
                    pose = new Pose(bone.jointTransform.position, bone.jointTransform.rotation);
                    return true;
                }
            return false;
        }
        public void Initialize(GameObject prefab, Material template, Color color)
        {
            // Instantiate inactive so the sample's automatic drivers never subscribe.
            gameObject.SetActive(false);
            var model = Instantiate(prefab, transform, false);
            var driver = model.GetComponentInChildren<XRHandSkeletonDriver>(true);
            if (driver == null) throw new InvalidOperationException("XR Hands rig joint bindings missing");
            bones = driver.jointTransformReferences.Where(b => b.jointTransform != null)
                .OrderBy(b => Depth(b.jointTransform)).ToArray();
            rest = bones.Select(b => new Pose(b.jointTransform.localPosition, b.jointTransform.localRotation)).ToArray();
            foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            renderers = model.GetComponentsInChildren<Renderer>(true);
            bool authored = model.GetComponentInChildren<AuthoredGloveVisual>(true) != null;
            if (authored) { stablePose = new StableGlovePose(bones); fingerAdjustment = new GloveFingerAdjustment(bones); }
            else { material = new Material(template); material.name = "Runtime glove material"; material.color = color; }
            foreach (var renderer in renderers)
            {
                if (!authored) renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
            SetVisible(false); gameObject.SetActive(true);
        }
        public void Apply(IReadOnlyGlovePose pose, double now)
        {
            if (stablePose != null)
            {
                bool visible = stablePose.Apply(pose, now);
                if (visible) fingerAdjustment.Apply();
                SetVisible(visible);
                return;
            }
            bool valid = pose.Tracked && now >= pose.Timestamp && now - pose.Timestamp <= .15;
            // Render from the same two anchors required by touch climbing.
            valid &= pose.TryGetJoint(XRHandJointID.Wrist.ToIndex(), out _) &&
                     pose.TryGetJoint(XRHandJointID.MiddleDistal.ToIndex(), out _);
            if (!valid) { SetVisible(false); return; }
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                if (pose.TryGetJoint(bone.xrHandJointID.ToIndex(), out var joint))
                    bone.jointTransform.SetPositionAndRotation(joint.position, joint.rotation);
                else
                    bone.jointTransform.SetLocalPositionAndRotation(rest[i].position, rest[i].rotation);
            }
            SetVisible(true);
        }
        public void SetVisible(bool visible)
        {
            Visible = visible;
            if (renderers != null) foreach (var renderer in renderers) renderer.enabled = visible;
        }
        static int Depth(Transform bone) { int depth = 0; while (bone.parent != null) { depth++; bone = bone.parent; } return depth; }
        void OnDisable() => SetVisible(false);
        void OnDestroy()
        {
            if (material == null) return;
#if UNITY_EDITOR
            if (!Application.isPlaying) { DestroyImmediate(material); return; }
#endif
            Destroy(material);
        }
    }
}
#endif
