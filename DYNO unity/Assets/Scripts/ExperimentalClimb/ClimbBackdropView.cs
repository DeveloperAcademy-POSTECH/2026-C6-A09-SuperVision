#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // Temporary background only, not a mounting surface. A future wall generator
    // can replace this view without changing layout, team holds or the climb motor.
    public sealed class ClimbBackdropView : MonoBehaviour
    {
        public float FrontDepth { get; private set; }
        public bool IsVisible => GetComponent<Renderer>().enabled;

        public void Configure(SeededClimbLayout layout, float holdSize, bool visible)
        {
            const float margin = .5f, thickness = .05f;
            var bounds = layout.Bounds;
            // A full fitted hold size also covers a model whose pivot is not at its centre.
            FrontDepth = bounds.max.z + holdSize + .04f;
            transform.localPosition = new Vector3(bounds.center.x, bounds.center.y, FrontDepth + thickness * .5f);
            transform.localScale = new Vector3(Mathf.Max(1.8f, bounds.size.x + margin * 2), bounds.size.y + margin * 2, thickness);
            var collider = GetComponent<Collider>();
            if (collider != null) collider.enabled = false;
            SetVisible(visible);
        }

        public void SetVisible(bool visible) => GetComponent<Renderer>().enabled = visible;
    }
}
#endif
