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
        StableGlovePose stablePose;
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
            stablePose = new StableGlovePose(bones);
            foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            renderers = model.GetComponentsInChildren<Renderer>(true);
            material = new Material(template); material.name = "Runtime glove material"; material.color = color;
            foreach (var renderer in renderers)
            {
                // The modeled glove has separate fabric and rubber materials.
                if (prefab.name != "LeftGlove_Tracked" &&
                    prefab.name != "DYNO Left Glove Tracking" &&
                    prefab.name != "DYNO Right Glove Tracking")
                    renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
            SetVisible(false); gameObject.SetActive(true);
        }
        public void Apply(IReadOnlyGlovePose pose, double now)
        {
            SetVisible(stablePose != null && stablePose.Apply(pose, now));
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
