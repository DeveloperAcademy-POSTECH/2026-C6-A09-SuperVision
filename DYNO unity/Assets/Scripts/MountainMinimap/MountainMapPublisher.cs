#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
namespace SuperVision.MountainMinimap
{
    // Read-only observer. No commands, hand input, or motor writes.
    [DefaultExecutionOrder(200)]
    public sealed class MountainMapPublisher : MonoBehaviour
    {
        DevelopmentCourseController controller;
        ExperimentalClimbRun previous;
        float nextPublish;
        public MountainMapProgress Progress { get; private set; }
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_MinimapGeometry(string json);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_MinimapProgress(float height, float goal, int active);
#endif
        void Awake() { controller = GetComponent<DevelopmentCourseController>(); }
        void LateUpdate()
        {
            var run = controller != null ? controller.courseView?.ClimbRun : null;
            if (run != previous) {
                previous = run; nextPublish = 0;
#if UNITY_VISIONOS && !UNITY_EDITOR
                RC_MinimapGeometry(run != null ? JsonUtility.ToJson(MountainMapGeometry.Create()) : "");
#endif
            }
            Progress = new MountainMapProgress(run?.Motor?.Height ?? 0, run?.Layout?.GoalHeight ?? 0);
            if (Time.unscaledTime < nextPublish) return;
            nextPublish = Time.unscaledTime + .1f;
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_MinimapProgress(Progress.height, Progress.goal, run != null && Progress.valid ? 1 : 0);
#endif
        }
        void OnDisable() {
            previous = null; Progress = default;
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_MinimapProgress(0, 0, 0); RC_MinimapGeometry("");
#endif
        }
    }
}
#endif
