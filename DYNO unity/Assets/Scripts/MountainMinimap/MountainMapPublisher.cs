#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
namespace SuperVision.MountainMinimap
{
    // Reads accepted progress only. Scene presentation never commands the game motor.
    [DefaultExecutionOrder(200)]
    public sealed class MountainMapPublisher : MonoBehaviour
    {
        DevelopmentCourseController controller;
        ExperimentalClimbRun previous;
        MountainMapSceneView view;
        public MountainMapProgress Progress { get; private set; }
        public Transform MapRoot => view != null ? view.transform : null;
        void Awake() { controller = GetComponent<DevelopmentCourseController>(); }
        void LateUpdate()
        {
            var run = controller != null ? controller.courseView?.ClimbRun : null;
            if (run != previous) {
                Clear(); previous = run;
                if (run != null && Camera.main != null) {
                    view = new GameObject("Spatial mountain minimap").AddComponent<MountainMapSceneView>();
                    view.Initialize(Camera.main.transform, controller.courseView.Backdrop.FrontDepth, controller.courseView.material);
                }
            }
            Progress = new MountainMapProgress(run != null ? run.ProgressFraction * run.Layout.GoalHeight : 0, run?.Layout?.GoalHeight ?? 0);
            if (view != null) {
                view.gameObject.SetActive(Progress.valid && controller.courseView.RevealProgress >= 1);
                view.ShowProgress(Progress.fraction);
            }
        }
        void Clear() { if (view != null) { view.gameObject.SetActive(false); Destroy(view.gameObject); } view = null; }
        void OnDisable() { Clear(); previous = null; Progress = default; }
    }
}
#endif
