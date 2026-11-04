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
        float nextNativePublish;
        bool nativeHoverEnabled;
        [System.Serializable] class HoverPacket {
            public bool visible;
            public float progress, width, height;
            public float[] matrix;
        }
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void RC_MinimapHoverPublish(string json);
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int RC_MinimapHoverIsEnabled();
#endif
        // Presentation only: no gaze state, game commands, or changes to accepted progress.
        void PublishHover() {
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (!nativeHoverEnabled) return;
            if (Time.unscaledTime < nextNativePublish) return;
            nextNativePublish = Time.unscaledTime + .05f;
            var packet = new HoverPacket { visible = view != null && view.gameObject.activeInHierarchy, progress = Progress.fraction };
            if (packet.visible) {
                view.GetHoverSurface(out var center, out var size);
                packet.width = size.x; packet.height = size.y;
                // Unity left-handed world -> native right-handed world. Flip local X so
                // the native attachment's +Z faces the player and its right edge stays right.
                Vector3 Convert(Vector3 value) => new Vector3(value.x, value.y, -value.z);
                var r=Convert(-view.transform.right); var u=Convert(view.transform.up);
                var f=Convert(view.transform.forward); var p=Convert(center);
                packet.matrix=new[]{r.x,r.y,r.z,0,u.x,u.y,u.z,0,f.x,f.y,f.z,0,p.x,p.y,p.z,1};
            }
            RC_MinimapHoverPublish(JsonUtility.ToJson(packet));
#endif
        }
        public MountainMapProgress Progress { get; private set; }
        public Transform MapRoot => view != null ? view.transform : null;
        void Awake() {
            controller = GetComponent<DevelopmentCourseController>();
#if UNITY_VISIONOS && !UNITY_EDITOR
            nativeHoverEnabled = RC_MinimapHoverIsEnabled() != 0;
#endif
        }
        void LateUpdate()
        {
            var run = controller != null ? controller.courseView?.ClimbRun : null;
            if (run != previous) {
                Clear(); previous = run;
            }
            // A new run may exist before its cliff is fitted. Retry until ready, using the
            // same captured frame as the course, never a later live head transform.
            if(run!=null && view==null && controller.courseView.Backdrop!=null && controller.courseView.Backdrop.IsBuilt) {
                var cliff=controller.courseView.Backdrop;
                float front=float.PositiveInfinity;
                foreach(float x in new[]{.16f,.52f})foreach(float y in new[]{-.59f,-.24f})front=Mathf.Min(front,cliff.DepthAt(x,y));
                view=new GameObject("Spatial mountain minimap").AddComponent<MountainMapSceneView>();
                view.Initialize(controller.courseView.PlacementPose,front,controller.courseView.material);
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
                PlacementDiagnostics.Mark("minimap-after-placement");
#endif
            }
            Progress = new MountainMapProgress(run != null ? run.ProgressFraction * run.Layout.GoalHeight : 0, run?.Layout?.GoalHeight ?? 0);
            if (view != null) {
                view.gameObject.SetActive(Progress.valid && controller.courseView.RevealProgress >= 1);
                view.ShowProgress(Progress.fraction);
            }
            PublishHover();
        }
        void Clear() { if (view != null) { view.gameObject.SetActive(false); Destroy(view.gameObject); } view = null; nextNativePublish=0; PublishHover(); }
        void OnDisable() { Clear(); previous = null; Progress = default; }
    }
}
#endif
