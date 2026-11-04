#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.CourseStart
{
    // SwiftUI displays labels. This camera-relative overlay dims Unity content only.
    public sealed class SpatialGameControls : MonoBehaviour
    {
        GameObject root;
        Material dimMaterial;
        float opacity, targetOpacity;
        // The visual state is already dimmed while the course grows in.  This slower
        // release lets the player settle into full colour after the countdown instead
        // of receiving a brightness jump on the first playable frame.
        const float FadeSeconds = 1.2f;
        public void Initialize(DevelopmentCourseController controller, Material material)
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Quad);
            root.name = "Gameplay dimming";
            Destroy(root.GetComponent<Collider>());
            if (Camera.main != null) {
                root.transform.SetParent(Camera.main.transform, false);
                root.transform.localPosition = new Vector3(0, 0, Mathf.Max(.3f, Camera.main.nearClipPlane + .1f));
                root.transform.localScale = Vector3.one * 20;
            }
            dimMaterial = new Material(Resources.Load<Shader>("GameplayDim"));
            root.GetComponent<Renderer>().sharedMaterial = dimMaterial;
            dimMaterial.SetFloat("_Opacity", 0);
        }
        public void ShowCountdown(int count) { SetDimmed(true); }
        public void BeginPlaying() { SetDimmed(false); }
        public void SetDimmed(bool dimmed) { targetOpacity = dimmed ? .4f : 0; }
        void Update()
        {
            if (dimMaterial == null) return;
            opacity = Mathf.MoveTowards(opacity, targetOpacity, .4f * Time.unscaledDeltaTime / FadeSeconds);
            dimMaterial.SetFloat("_Opacity", opacity);
        }
        public void Dispose() {
            if (root != null) Destroy(root);
            if (dimMaterial != null) Destroy(dimMaterial);
            root = null; dimMaterial = null;
        }
        void OnDestroy() { Dispose(); }
    }
}
#endif
