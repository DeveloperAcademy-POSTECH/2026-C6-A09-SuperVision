#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
namespace SuperVision.CourseStart
{
    // Temporary spatial countdown only. The pause control is provided by SwiftUI.
    public sealed class SpatialGameControls : MonoBehaviour
    {
        GameObject root;
        TextMesh number;
        public void Initialize(DevelopmentCourseController controller, Material material)
        {
            root = new GameObject("Spatial game controls");
            if (Camera.main != null) {
                var head = Camera.main.transform;
                var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                root.transform.SetPositionAndRotation(head.position, forward.sqrMagnitude > .01f ? Quaternion.LookRotation(forward) : Quaternion.identity);
            }
            var label = new GameObject("Countdown"); label.transform.SetParent(root.transform, false);
            label.transform.localPosition = new Vector3(0, .05f, 1.25f);
            number = label.AddComponent<TextMesh>(); number.anchor = TextAnchor.MiddleCenter;
            number.alignment = TextAlignment.Center; number.fontSize = 96; number.characterSize = .05f; number.color = Color.white;
        }
        public void ShowCountdown(int count) { number.gameObject.SetActive(true); number.text = count.ToString(); }
        public void BeginPlaying() { number.gameObject.SetActive(false); }
        public void Dispose() { if (root != null) Destroy(root); root = null; }
        void OnDestroy() { if (root != null) Dispose(); }
    }
}
#endif
