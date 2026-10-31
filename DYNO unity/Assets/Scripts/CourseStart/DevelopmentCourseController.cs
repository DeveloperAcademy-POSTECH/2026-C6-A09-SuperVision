#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using SuperVision.ReachData;
using UnityEngine;
namespace SuperVision.CourseStart
{
    // Coordinates preparation and countdown; visuals and measurement are separate dependencies.
    public sealed class DevelopmentCourseController : MonoBehaviour
    {
        public enum Phase { Title, Preparing, Countdown, Playing, Error, Dissolving, Paused, Completed }
        public Phase CurrentPhase { get; private set; }
        public int Countdown { get; private set; }
        public TextAsset syntheticInput;
        public PlaceholderCourseView courseView;
        Coroutine preparation;
        SpatialGameControls controls;
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentPopCommand();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublish(int phase, int countdown);
        void Start() { RC_DevelopmentPublish(0, 0); RC_DevelopmentPopCommand(); }
        void Update()
        {
            if (CurrentPhase != Phase.Title && CurrentPhase != Phase.Error && !UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady())
                ReturnToTitle();
            int command = RC_DevelopmentPopCommand();
            if (command == 1) { ReturnToTitle(); Begin(); }
            if (command == 2) ReturnToTitle();
            if (command == 3) Resume();
            if (command == 4) Pause();
            RC_DevelopmentPublish((int)CurrentPhase, Countdown);
        }
#endif
        public void Begin()
        {
            if (CurrentPhase != Phase.Title) return;
            preparation = StartCoroutine(Prepare());
        }
        IEnumerator Prepare()
        {
            CurrentPhase = Phase.Preparing;
            yield return null;
            try
            {
                if (syntheticInput == null || courseView == null) throw new InvalidOperationException("Development input/view missing");
                var result = ReachWorkspaceReader.Read(syntheticInput.text);
                if (!result.isSynthetic || result.workflowStatus != "completed") throw new InvalidOperationException("Completed synthetic result required");
                if (result.arms == null || result.arms.Length != 2 || Array.Exists(result.arms,
                    arm => arm.workflowStatus != "completed" || arm.workspace == null || arm.workspace.status == "empty" || arm.workspace.points == null || arm.workspace.points.Length == 0))
                    throw new InvalidOperationException("Bilateral observation data required for this development fixture");
                courseView.Prepare();
                courseView.ClimbRun.TrackingRestRequested += Pause;
                courseView.ClimbRun.Completed += Complete;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[DevelopmentCourse] " + error.Message);
                courseView?.Clear(); CurrentPhase = Phase.Error; preparation = null; yield break;
            }
            CurrentPhase = Phase.Dissolving;
            const float duration = .8f;
            float elapsed = 0;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                courseView.SetReveal(Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / duration)));
                yield return null;
            }
            courseView.SetReveal(1);
            controls = gameObject.AddComponent<SpatialGameControls>(); controls.Initialize(this, courseView.material);
            CurrentPhase = Phase.Countdown;
            for (int i = 3; i > 0; i--) { Countdown = i; controls.ShowCountdown(i); yield return new WaitForSecondsRealtime(1); }
            Countdown = 0; controls.BeginPlaying(); courseView.SetPaused(false); CurrentPhase = Phase.Playing; preparation = null;
        }
        void Complete()
        {
            if(CurrentPhase != Phase.Playing)return;
            CurrentPhase=Phase.Completed;
        }
        public void Pause()
        {
            if (CurrentPhase != Phase.Playing) return;
            courseView.SetPaused(true); CurrentPhase = Phase.Paused;
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_DevelopmentPublish((int)CurrentPhase, Countdown);
#endif
        }
        public void Resume() { if (CurrentPhase == Phase.Paused) { courseView.SetPaused(false); CurrentPhase = Phase.Playing; } }
        public void ReturnToTitle()
        {
            if (preparation != null) StopCoroutine(preparation);
            preparation = null; if (controls != null) { controls.Dispose(); Destroy(controls); controls = null; } courseView?.Clear(); Countdown = 0; CurrentPhase = Phase.Title;
        }
    }
}
#endif
