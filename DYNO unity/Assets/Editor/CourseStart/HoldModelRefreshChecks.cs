using System;
using System.Collections.Generic;
using System.Linq;
using SuperVision.Climbing;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolates imported hold geometry from title/measurement/environment preparation.
// This is an Editor asset/contact check, not a full game-entry or device test.
[InitializeOnLoad]
public static class HoldModelRefreshChecks
{
    const string Key = "DYNO.HoldModelRefreshChecks";
    static double started;
    static int fittedFrame = -1;
    static HoldModelRefreshChecks() { if (SessionState.GetBool(Key, false)) Attach(); }
    static void Attach() { started = EditorApplication.timeSinceStartup; EditorApplication.update += Tick; }

    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Asset test camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.gameObject.AddComponent<AudioListener>();
        SessionState.SetBool(Key, true);
        Attach();
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup - started > 60) throw new Exception("Hold fitting timeout");
            if (!EditorApplication.isPlaying) return;
            var run = UnityEngine.Object.FindFirstObjectByType<ExperimentalClimbRun>();
            if (run == null)
            {
                var root = new GameObject("Hold asset verification");
                var scenery = new GameObject("Moving frame").transform;
                scenery.SetParent(root.transform, false);
                root.AddComponent<ExperimentalClimbRun>().Initialize(
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab"),
                    scenery, new SeededClimbLayout(20261031, new ClimbLayoutSettings()));
                return;
            }
            if (!run.VisualsFitted) return;
            if (fittedFrame < 0) { fittedFrame = Time.frameCount; return; }
            if (Time.frameCount <= fittedFrame + 1) return;
            var variants = new HashSet<string>();
            foreach (var hold in run.Holds)
            {
                var model = hold.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.StartsWith("Hold") && t.name.EndsWith("(Clone)"));
                Check(model != null, "Team prefab instantiates an ordinary model");
                variants.Add(model.name.Replace("(Clone)", ""));
                var contact = hold.GetComponent<OrientedHoldContact>();
                Check(contact != null && contact.LocalBounds.size.sqrMagnitude > 0, "Fitted nonempty contact");
                var renderers = hold.transform.Find("Visual").GetComponentsInChildren<Renderer>()
                    .Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                // Live feedback deforms the rendered surface slightly around the fitted size.
                float visualSize = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
                float approachScale = hold.GetComponent<HoldFeedbackController>().ApproachScale;
                if (hold.UsesAuthoredVariant)
                {
                    var dimensions = Vector3.Scale(contact.LocalBounds.size,hold.transform.lossyScale);
                    visualSize = Mathf.Max(dimensions.x,Mathf.Max(dimensions.y,dimensions.z));
                    approachScale = 1;
                }
                float targetSize = hold.UsesAuthoredVariant ? ExperimentalClimbRun.NewBasicHoldSize : ExperimentalClimbRun.HoldVisualSize;
                Check(Mathf.Abs(visualSize - targetSize * approachScale) < .003f,
                    "Nominal basic size with approach animation");
                var center = run.transform.InverseTransformPoint(contact.transform.TransformPoint(contact.LocalBounds.center));
                Check(run.Distance(run.Holds.IndexOf(hold), center) < .00001f, "Model center is reachable");
                var outside = contact.LocalBounds.max + Vector3.one;
                Check(contact.Distance(contact.transform.TransformPoint(outside)) > .05f, "Outside model is not contact");
                foreach (bool autoGrab in new[] { true, false })
                {
                    var settings = new ClimbPrototypeSettings { autoGrab = autoGrab };
                    var motor = new VerticalClimbMotor(settings, new PrototypeGripProvider(settings), run, run.Count - 1, 100);
                    for (int n = 0; n < 12; n++)
                    {
                        double time = 1 + n * .02;
                        motor.Step(new ClimbHandFrame { tracked = true, gripKnown = true, squeezed = true,
                            wrist = center - Vector3.up * Mathf.Max(0, n - 5) * .004f,
                            contact = center, sourceTime = time }, default, time);
                    }
                    Check(motor.Grips.Held(0) == run.Holds.IndexOf(hold) && motor.Height > .01f, "Actual fitted hold supports touch/fist pull");
                }
                hold.GetComponent<HoldFeedbackController>().SetState(HoldFeedbackState.Holding);
                hold.GetComponent<HoldFeedbackController>().ResetFeedback();
            }
            Check(variants.IsSubsetOf(new[] { "Hold01", "Hold02", "Hold03", "Hold04", "Hold07", "Hold08", "Hold09", "Hold10", "Hold11" }) && variants.Count > 4, "Old and new basic variants exercised; no cross/large in basic pool");
            ChalkFeedbackChecks.Verify(run);
            Debug.Log("HOLD_MODEL_REFRESH_PASS holds=" + run.Count + " variants=" + variants.Count + " size/contact/outside/touch/fist/pull/feedback/chalk");
            Finish(0);
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }

    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static void Finish(int code) { SessionState.EraseBool(Key); EditorApplication.update -= Tick; EditorApplication.Exit(code); }
}
