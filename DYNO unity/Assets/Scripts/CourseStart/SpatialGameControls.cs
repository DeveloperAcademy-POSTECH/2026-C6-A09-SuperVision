#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
#if UNITY_VISIONOS && !UNITY_EDITOR
using UnityEngine.InputSystem;
using UnityEngine.XR.VisionOS.InputDevices;
using UnityEngine.XR.VisionOS;
#endif
namespace SuperVision.CourseStart
{
    // Developer-only spatial controls. Input is independent of teammate hold interaction.
    public sealed class SpatialGameControls : MonoBehaviour
    {
        DevelopmentCourseController owner;
        GameObject root, button, icon;
        TextMesh number;
        public void Initialize(DevelopmentCourseController controller, Material material)
        {
            owner = controller; root = new GameObject("Spatial game controls");
            if (Camera.main != null) {
                var head = Camera.main.transform;
                var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                root.transform.SetPositionAndRotation(head.position, forward.sqrMagnitude > .01f ? Quaternion.LookRotation(forward) : Quaternion.identity);
            }
            var label = new GameObject("Countdown"); label.transform.SetParent(root.transform, false);
            label.transform.localPosition = new Vector3(0, .05f, 1.25f);
            number = label.AddComponent<TextMesh>(); number.anchor = TextAnchor.MiddleCenter;
            number.alignment = TextAlignment.Center; number.fontSize = 96; number.characterSize = .05f; number.color = Color.white;
            button = GameObject.CreatePrimitive(PrimitiveType.Cube); button.name = "Pause button";
            button.transform.SetParent(root.transform, false); button.transform.localPosition = new Vector3(0, -.36f, .8f);
            button.transform.localScale = new Vector3(.20f, .09f, .025f);
            var renderer = button.GetComponent<Renderer>(); if (material != null) renderer.material = material;
            renderer.material.color = new Color(.08f, .23f, .28f);
            icon = new GameObject("Pause symbol"); icon.transform.SetParent(root.transform, false);
            icon.transform.localPosition = new Vector3(0, -.36f, .775f);
            var text = icon.AddComponent<TextMesh>(); text.text = "II"; text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center; text.fontSize = 64; text.characterSize = .02f; text.color = Color.white;
            button.SetActive(false); icon.SetActive(false);
        }
        public void ShowCountdown(int count) { number.gameObject.SetActive(true); number.text = count.ToString(); }
        public void BeginPlaying() { number.gameObject.SetActive(false); button.SetActive(true); icon.SetActive(true); }
        void Update()
        {
            if (owner == null || owner.CurrentPhase != DevelopmentCourseController.Phase.Playing || button == null) return;
#if UNITY_VISIONOS && !UNITY_EDITOR
            var device = InputSystem.GetDevice<VisionOSSpatialPointerDevice>();
            if (device == null) return;
            foreach (var pointer in device.inputs) {
                if (pointer == null) continue;
                var state = pointer.ReadValue();
                if (state.phase != VisionOSSpatialPointerPhase.Began) continue;
                var tracking = Camera.main != null ? Camera.main.transform.parent : null;
                var origin = tracking != null ? tracking.TransformPoint(state.startRayOrigin) : state.startRayOrigin;
                var direction = tracking != null ? tracking.TransformDirection(state.startRayDirection) : state.startRayDirection;
                if (button.GetComponent<Collider>().Raycast(new Ray(origin, direction), out _, 5f)) { owner.Pause(); break; }
            }
#endif
        }
        public void Dispose() { if (button != null) { var renderer = button.GetComponent<Renderer>(); if (renderer != null) Destroy(renderer.material); } if (root != null) Destroy(root); root = null; }
        void OnDestroy() { if (root != null) Dispose(); }
    }
}
#endif
