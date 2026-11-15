#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.XR.Hands;
using System.Collections.Generic;

namespace SuperVision.VirtualGloves
{
    // Independent of grip rules and moving scenery. Lifetime is the current game visit.
    public sealed class VirtualGlovePresenter : MonoBehaviour
    {
        readonly GlovePose[] display = { new GlovePose(), new GlovePose() };
        readonly VirtualGloveRig[] rigs = new VirtualGloveRig[2];
        readonly Dictionary<Renderer, bool> sceneHandVisibility = new Dictionary<Renderer, bool>();
        IGlovePoseMapping mapping = new IdentityGlovePoseMapping();
        GloveTrackingSource source;
        public bool UsesSimulatedInput { get; private set; }
        bool presentationEnabled = true;
        public void SetPresentationEnabled(bool value)
        {
            if (presentationEnabled == value) return;
            presentationEnabled = value;
            for (int h = 0; h < 2; h++) ApplyDisplay(h);
        }
        void ApplyDisplay(int hand)
        {
            if (rigs[hand] == null) return;
            if (presentationEnabled) rigs[hand].Apply(display[hand], Time.realtimeSinceStartupAsDouble);
            else rigs[hand].SetVisible(false);
        }
        public bool IsVisible(int hand) => rigs[hand] != null && rigs[hand].Visible;
        public bool TryGetRenderedJoint(int hand, XRHandJointID joint, out Pose pose)
        {
            pose = default;
            return isActiveAndEnabled && presentationEnabled && hand >= 0 && hand < rigs.Length &&
                rigs[hand] != null && rigs[hand].TryGetRenderedJoint(joint, out pose);
        }
        public void Initialize(GameObject left, GameObject right, Material material)
        {
            for (int h = 0; h < 2; h++)
            {
                var obj = new GameObject(h == 0 ? "Left virtual glove" : "Right virtual glove");
                obj.transform.SetParent(transform, false);
                rigs[h] = obj.AddComponent<VirtualGloveRig>();
                rigs[h].Initialize(h == 0 ? left : right, material, h == 0 ? new Color(.10f, .65f, .85f) : new Color(1f, .52f, .16f));
            }
            source = gameObject.AddComponent<GloveTrackingSource>(); source.Updated += OnTrackedPose;
            HideSceneHands();
        }
        void HideSceneHands()
        {
            // The measurement scene also owns an XR Hands sample model. Keep its tracking
            // alive, but prevent it drawing over the game gloves for this visit.
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var driver in root.GetComponentsInChildren<XRHandSkeletonDriver>(true))
                {
                    if (driver.GetComponentInParent<VirtualGloveRig>(true) != null) continue;
                    foreach (var renderer in driver.GetComponentsInChildren<Renderer>(true))
                    {
                        if (sceneHandVisibility.ContainsKey(renderer)) continue;
                        sceneHandVisibility.Add(renderer, renderer.forceRenderingOff);
                        // XRHandMeshController updates enabled when tracking changes.
                        renderer.forceRenderingOff = true;
                    }
                }
        }
        public void SetMapping(IGlovePoseMapping value) => mapping = value ?? new IdentityGlovePoseMapping();
        void OnTrackedPose(int hand, IReadOnlyGlovePose pose)
        {
            if (!UsesSimulatedInput) Present(hand, pose);
        }
        void Present(int hand, IReadOnlyGlovePose pose)
        {
            mapping.Map(hand, pose, display[hand]);
            ApplyDisplay(hand);
        }
        // Explicit fixture path only. Ordinary game entry never enables this.
        public void SubmitSimulatedPose(int hand, IReadOnlyGlovePose pose)
        {
            UsesSimulatedInput = true; Present(hand, pose);
        }
        void LateUpdate()
        {
            for (int h = 0; h < 2; h++)
                ApplyDisplay(h);
        }
        void OnDisable()
        {
            if (source != null) { source.Updated -= OnTrackedPose; source.enabled = false; }
            foreach (var rig in rigs) if (rig != null) rig.SetVisible(false);
            foreach (var item in sceneHandVisibility)
                if (item.Key != null) item.Key.forceRenderingOff = item.Value;
            sceneHandVisibility.Clear();
        }
    }
}
#endif
