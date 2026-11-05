#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.Linq;
using SuperVision.CourseStart;
using SuperVision.VirtualGloves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Hands;
using Debug = UnityEngine.Debug;

// Exercise the real measurement scene, which contains a separate XR Hands sample model.
[InitializeOnLoad]
public static class GloveVisibilityChecks
{
    const string Key = "DYNO.GloveVisibilityChecks";
    static Stopwatch timeout;
    static PlaceholderCourseView view;
    static XRHandSkeletonDriver sample;
    static Renderer sampleRenderer, alreadyHidden, unrelated;
    static bool sampleEnabled;
    static int visit;
    static GloveVisibilityChecks() { if (SessionState.GetBool(Key, false)) Attach(); }
    static void Attach() { timeout = Stopwatch.StartNew(); EditorApplication.update += Tick; }
    public static void Run()
    {
        EditorSceneManager.OpenScene(ReachMeasurementSetup.ScenePath);
        TitleSceneBuildProcessor.Configure(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        SessionState.SetBool(Key, true);
        Attach();
        EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            if (timeout.Elapsed.TotalSeconds > 120) throw new Exception("Glove visibility check timed out");
            if (!EditorApplication.isPlaying || !Application.isPlaying) return;
            if (view == null)
            {
                view = UnityEngine.Object.FindFirstObjectByType<PlaceholderCourseView>();
                sample = UnityEngine.Object.FindFirstObjectByType<XRHandSkeletonDriver>();
                Check(view != null && sample != null, "Real scene must contain game composition and sample hand");
                sampleRenderer = sample.GetComponentInChildren<Renderer>(true);
                Check(sampleRenderer != null && !sampleRenderer.forceRenderingOff, "Sample hand starts renderable");
                sampleEnabled = sample.enabled;
                var inactive = UnityEngine.Object.Instantiate(sample.gameObject);
                inactive.name = "Already hidden sample fixture";
                inactive.SetActive(false);
                alreadyHidden = inactive.GetComponentInChildren<Renderer>(true);
                alreadyHidden.forceRenderingOff = true;
                unrelated = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>();
            }
            // Allow deferred destruction from the previous visit to finish before entering again.
            Check(view.GetComponentsInChildren<VirtualGloveRig>(true).Length == 0, "Previous gloves disposed");
            view.Prepare(new Pose(view.transform.position, view.transform.rotation));
            Check(sampleRenderer.forceRenderingOff, "Game must suppress the scene's duplicate sample hand");
            Check(sample.enabled == sampleEnabled && sample.gameObject.activeInHierarchy, "Sample tracking remains active");
            Check(alreadyHidden.forceRenderingOff && !alreadyHidden.gameObject.activeInHierarchy, "Inactive sample is not activated");
            Check(!unrelated.forceRenderingOff, "Unrelated scene geometry remains visible");
            VirtualGloveChecks.Verify(view);
            var rigs = view.Gloves.GetComponentsInChildren<VirtualGloveRig>();
            Check(rigs.Length == 2, "Exactly two game gloves");
            var poses = new GlovePose[2];
            for (int h = 0; h < rigs.Length; h++)
            {
                var pose = new GlovePose();
                poses[h] = pose;
                pose.Reset(true, Time.realtimeSinceStartupAsDouble);
                foreach (var bone in rigs[h].GetComponentInChildren<XRHandSkeletonDriver>().jointTransformReferences)
                    if (bone.jointTransform != null && bone.xrHandJointID != XRHandJointID.Palm)
                        pose.SetJoint(bone.xrHandJointID.ToIndex(), new Pose(bone.jointTransform.position, bone.jointTransform.rotation));
                view.Gloves.SubmitSimulatedPose(h, pose);
                Check(rigs[h].Visible && rigs[h].GetComponentsInChildren<Renderer>().All(r => r.enabled && !r.forceRenderingOff), "Both game gloves remain renderable");
            }
            view.Gloves.SetPresentationEnabled(false);
            for (int h = 0; h < 2; h++) view.Gloves.SubmitSimulatedPose(h, poses[h]);
            view.Gloves.SendMessage("LateUpdate");
            Check(rigs.All(r => !r.Visible), "Menu hides both gloves across tracking/render updates");
            Check(sampleRenderer.forceRenderingOff && view.Gloves.enabled && view.Gloves.GetComponent<GloveTrackingSource>().enabled,
                "Menu retains tracking source and scene sample suppression");
            view.Gloves.SetPresentationEnabled(true);
            Check(rigs.All(r => r.Visible), "Resume restores both fresh tracked gloves");
            view.Gloves.SetPresentationEnabled(false);
            for (int h = 0; h < 2; h++)
            {
                poses[h].Reset(false, Time.realtimeSinceStartupAsDouble);
                view.Gloves.SubmitSimulatedPose(h, poses[h]);
            }
            view.Gloves.SetPresentationEnabled(true);
            Check(rigs.All(r => !r.Visible), "Resume after tracking loss cannot show stale gloves");
            // XRHandMeshController changes enabled on tracking acquired/lost; suppression must survive it.
            sampleRenderer.enabled = false;
            sampleRenderer.enabled = true;
            Check(sampleRenderer.forceRenderingOff, "Sample tracking recovery cannot reveal duplicate");
            view.SetPaused(true);
            Check(sampleRenderer.forceRenderingOff, "Pause keeps duplicate hidden");
            view.SetPaused(false);
            if (visit == 2) view.Gloves.gameObject.SetActive(false);
            view.Clear();
            Check(!sampleRenderer.forceRenderingOff && sampleRenderer.enabled, "Exit restores sample display without overwriting tracking visibility");
            Check(alreadyHidden.forceRenderingOff, "Exit preserves pre-existing hidden state");
            Check(sample.enabled == sampleEnabled, "Tracking driver state preserved after exit");
            if (++visit == 3)
            {
                Debug.Log("GLOVE_VISIBILITY_CHECKS_PASSED: menu hide/update/resume/loss; real scene, bilateral poses, repeat visits, pause, tracking recovery, disable/clear restoration, inactive/unrelated preservation");
                Finish(0);
            }
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Finish(int code)
    {
        SessionState.EraseBool(Key);
        EditorApplication.update -= Tick;
        EditorApplication.Exit(code);
    }
}
#endif
