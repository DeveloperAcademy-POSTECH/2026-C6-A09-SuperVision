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
        Renderer[] renderers;
        Material material;
        public bool Visible { get; private set; }
        public void Initialize(GameObject prefab, Material template, Color color)
        {
            // Instantiate inactive so the sample's automatic drivers never subscribe.
            gameObject.SetActive(false);
            var model = Instantiate(prefab, transform, false);
            var driver = model.GetComponentInChildren<XRHandSkeletonDriver>(true);
            if (driver == null) throw new InvalidOperationException("XR Hands rig joint bindings missing");
            bones = driver.jointTransformReferences.Where(b => b.jointTransform != null)
                .OrderBy(b => Depth(b.jointTransform)).ToArray();
            foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            renderers = model.GetComponentsInChildren<Renderer>(true);
            material = new Material(template); material.name = "Runtime glove material"; material.color = color;
            foreach (var renderer in renderers)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
            SetVisible(false); gameObject.SetActive(true);
        }
        public void Apply(IReadOnlyGlovePose pose, double now)
        {
            bool valid = pose.Tracked && now >= pose.Timestamp && now - pose.Timestamp <= .15;
            // visionOS does not supply Palm. All actual deforming finger joints must be valid.
            foreach (var bone in bones)
                if (bone.xrHandJointID != XRHandJointID.Palm && !pose.TryGetJoint(bone.xrHandJointID.ToIndex(), out _)) valid = false;
            if (!valid) { SetVisible(false); return; }
            foreach (var bone in bones)
                if (pose.TryGetJoint(bone.xrHandJointID.ToIndex(), out var joint))
                    bone.jointTransform.SetPositionAndRotation(joint.position, joint.rotation);
            SetVisible(true);
        }
        public void SetVisible(bool visible)
        {
            Visible = visible;
            if (renderers != null) foreach (var renderer in renderers) renderer.enabled = visible;
        }
        static int Depth(Transform bone) { int depth = 0; while (bone.parent != null) { depth++; bone = bone.parent; } return depth; }
        void OnDisable() => SetVisible(false);
        void OnDestroy() { if (material != null) Destroy(material); }
    }
}
#endif
