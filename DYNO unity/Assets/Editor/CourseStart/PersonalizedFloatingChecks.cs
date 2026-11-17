using System;
using SuperVision.ExperimentalClimb;
using SuperVision.ReachData;
using UnityEditor;
using UnityEngine;

public static class PersonalizedFloatingChecks
{
    public static void Run()
    {
        try
        {
            var data = ReachWorkspaceReader.Read(PersonalizedExperiment.ReadBundledMeasurement());
            var readExample = PersonalizedExperiment.BundledMeasurementReader();
            var plan = FloatingReachInput.ForMeasuredCourse(data, 1, () => throw new Exception("Unexpected fallback"));
            foreach (var hand in new[] { 0, 1 })
            {
                var side = hand == 0 ? "left" : "right";
                var insufficient = new Result { affectedSide = side, workflowStatus = "completed",
                    arms = new[] { new Arm { hand = side, workflowStatus = "completed",
                        assumedRegion = new AssumedRegion { status = "insufficient" } } } };
                var fallback = FloatingReachInput.ForMeasuredCourse(insufficient, hand, readExample);
                fallback.PrepareCourses(false, default);
                var pairs = fallback.PreparedCourse(false, main: true).PersonalizedTransitions;
                if (!fallback.UsesExampleLayout || pairs.Count == 0 || pairs.Exists(pair => pair.Hand != hand))
                    throw new Exception("Missing same-hand example layout");
            }
            var replay = Environment.GetEnvironmentVariable("DYNO_FLOATING_CHECK_WORKSPACE");
            if (!string.IsNullOrEmpty(replay))
            {
                var measured = ReachWorkspaceReader.Read(System.IO.File.ReadAllText(replay));
                var actual = FloatingReachInput.PrepareMeasuredCourse(measured, measured.affectedSide == "left" ? 0 : 1, false, readExample, default);
                Debug.Log($"MEASURED_REPLAY example={actual.UsesExampleLayout} hand={actual.Hand}");
            }
            if (plan.Hand != 1 || data.GetArm("left").assumedRegion != null)
                throw new Exception("Expected the recorded right-hand-only fixture");
            var cancelled = new System.Threading.CancellationToken(true);
            try { plan.PrepareCourses(false, cancelled); throw new Exception("Cancellation ignored"); }
            catch (OperationCanceledException) {}
            System.Threading.Tasks.Task.Run(() => plan.PrepareCourses(false, default)).GetAwaiter().GetResult();
            foreach (bool final in new[] { false, true })
            {
                var baseline = new FloatingDemoCourse(mainCourse: true, finalIsland: final);
                var route = plan.PreparedCourse(false, main: true, final: final);
                if (!ReferenceEquals(route, plan.PreparedCourse(false, main: true, final: final)))
                    throw new Exception("Runtime must reuse the precomputed route");
                if (route.PersonalizedTransitions.Count == 0) throw new Exception("No personalized transitions");
                foreach (var pair in route.PersonalizedTransitions)
                {
                    var a = route[pair.A].position;
                    var delta = route[pair.B].position - a;
                    var start = pair.Start;
                    var direction = Vector3.up;
                    var expected = direction * (pair.SupportedLength * PersonalizedCourse.ChallengeFraction - PersonalizedCourse.BoundaryReserve + plan.ChallengeExtraRise);
                    if ((delta - expected).magnitude > .00001f) throw new Exception("Game B spacing must equal measured reach plus the requested rise");
                    if (Mathf.Abs(delta.x) > .00001f || Mathf.Abs(delta.z) > .00001f ||
                        (pair.Target - start + Vector3.up * plan.ChallengeExtraRise - pair.Offset).magnitude > .00001f || !plan.Supports(pair.Target))
                        throw new Exception("Vertical target or measured/applied record mismatch");
                    if (pair.Hand != plan.Hand) throw new Exception("Unexpected transition hand");
                    var measuredDelta = pair.Target - start;
                    int samples = Mathf.CeilToInt(measuredDelta.magnitude / .02f);
                    for (int sample = 0; sample <= samples; sample++)
                        if (!plan.Supports(start + measuredDelta * (sample / (float)samples)))
                            throw new Exception("Unsupported personalized transition sample");
                    if (route.FacetFor(pair.A) == route.FacetFor(pair.B))
                        throw new Exception("Challenge must cross facets");
                    Debug.Log($"REACH_PAIR final={final} A={pair.A} B={pair.B} hand={pair.Hand} old={baseline[pair.B].position.y-baseline[pair.A].position.y:F3} new={delta.y:F3} supported={pair.SupportedLength:F3}");
                }
                foreach (var f in route.Facets)
                    for (int i = f.First; i < f.First + f.Count; i++)
                        if (((route[i].position - route[f.First].position) -
                             (baseline[i].position - baseline[f.First].position)).magnitude > .00001f)
                            throw new Exception("Hold spacing changed inside a facet");
                var mesh = route.BuildIslands(route[route.Count - 1].position.y + .33f);
                if (mesh.vertexCount == 0) throw new Exception("Empty personalized mesh");
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            Debug.Log("PERSONALIZED_FLOATING_LAYOUT_PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
