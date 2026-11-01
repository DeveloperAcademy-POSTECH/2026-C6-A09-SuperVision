#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.VirtualGloves
{
    // Independent of grip rules and moving scenery. Lifetime is the current game visit.
    public sealed class VirtualGlovePresenter : MonoBehaviour
    {
        readonly GlovePose[] display = { new GlovePose(), new GlovePose() };
        readonly VirtualGloveRig[] rigs = new VirtualGloveRig[2];
        IGlovePoseMapping mapping = new IdentityGlovePoseMapping();
        GloveTrackingSource source;
        public bool UsesSimulatedInput { get; private set; }
        public bool IsVisible(int hand) => rigs[hand] != null && rigs[hand].Visible;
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
        }
        public void SetMapping(IGlovePoseMapping value) => mapping = value ?? new IdentityGlovePoseMapping();
        void OnTrackedPose(int hand, IReadOnlyGlovePose pose)
        {
            if (!UsesSimulatedInput) Present(hand, pose);
        }
        void Present(int hand, IReadOnlyGlovePose pose)
        {
            mapping.Map(hand, pose, display[hand]);
            rigs[hand].Apply(display[hand], Time.realtimeSinceStartupAsDouble);
        }
        // Explicit fixture path only. Ordinary game entry never enables this.
        public void SubmitSimulatedPose(int hand, IReadOnlyGlovePose pose)
        {
            UsesSimulatedInput = true; Present(hand, pose);
        }
        void LateUpdate()
        {
            for (int h = 0; h < 2; h++)
                if (rigs[h] != null) rigs[h].Apply(display[h], Time.realtimeSinceStartupAsDouble);
        }
        void OnDisable()
        {
            if (source != null) { source.Updated -= OnTrackedPose; source.enabled = false; }
            foreach (var rig in rigs) if (rig != null) rig.SetVisible(false);
        }
    }
}
#endif
