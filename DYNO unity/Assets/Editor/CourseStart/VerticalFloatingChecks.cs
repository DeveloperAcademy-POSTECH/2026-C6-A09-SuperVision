using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.ReachData;
using UnityEditor;
using UnityEngine;

// Real stored inputs and explicitly modified engineering inputs; no headset/comfort claim.
public static class VerticalFloatingChecks
{
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    static FloatingReachInput Read(string path) => new FloatingReachInput(ReachWorkspaceReader.Read(File.ReadAllText(path)));
    public static void Run()
    {
        try
        {
            var lengths = new HashSet<int>();
            foreach (int height in new[] { 145, 155, 165, 175, 185 })
            {
                var path = $"../Native/Assets/ReleaseGameProfiles/height-{height}-left.json";
                var reach = Read(path);
                Require(!reach.Input.isSynthetic && !reach.UsesExampleLayout, "Profile provenance changed");
                foreach (bool longReach in new[] { false, true })
                {
                    reach = Read(path);
                    reach.PrepareCourses(longReach, default);
                    foreach (bool final in new[] { false, true })
                    {
                        var route = reach.PreparedCourse(longReach, main: true, final: final);
                        VerifyLayout(route);
                        lengths.Add(Mathf.RoundToInt(route.PersonalizedTransitions[0].Offset.y * 10000));
                        Debug.Log($"VERTICAL_PROFILE height={height} long={longReach} final={final} gap={route.PersonalizedTransitions[0].Offset.y:F4} example={reach.UsesExampleLayout}");
                    }
                }
            }
            Require(lengths.Count > 1, "Distinct recorded profiles must change Y spacing");
            var recorded = ReachWorkspaceReader.Read(PersonalizedExperiment.ReadBundledMeasurement());
            int hand = recorded.affectedSide == "left" ? 0 : 1;
            var actual = FloatingReachInput.PrepareMeasuredCourse(recorded, hand, false,
                () => throw new Exception("Recorded input silently became an example"), default);
            VerifyLayout(actual.PreparedCourse(false, main: true));
            Require(!actual.UsesExampleLayout, "Selected measurement provenance lost");

            // Explicit engineering mutation of the recorded region, not a new user measurement.
            var shorter = JsonUtility.FromJson<Result>(JsonUtility.ToJson(recorded));
            var region = shorter.GetArm(shorter.affectedSide).assumedRegion;
            var center = region.center.Vector;
            foreach (var node in region.nodes)
            {
                node.position.y = center.y + (node.position.y - center.y) * .7f;
                node.radius = Vector3.Distance(center, node.position.Vector);
            }
            var altered = new FloatingReachInput(shorter);
            var alteredRoute = new FloatingDemoCourse(mainCourse: true, reachPlan: altered);
            VerifyLayout(alteredRoute);
            float before = actual.PreparedCourse(false, main: true).PersonalizedTransitions[0].Offset.y;
            float after = alteredRoute.PersonalizedTransitions[0].Offset.y;
            Require(after < before - .02f, "Different vertical measurement failed to change Y gap");
            Debug.Log($"VERTICAL_MUTATION engineeringOnly=true before={before:F4} after={after:F4}");

            // Large sideways extent cannot supply a missing vertical connection.
            foreach (var node in region.nodes)
            {
                node.position.y = center.y + (node.position.y - center.y) * .01f;
                node.position.x = center.x + (node.position.x - center.x) * 3;
                node.radius = Vector3.Distance(center, node.position.Vector);
            }
            ExpectUnsupported(new FloatingReachInput(shorter));
            var readExample = PersonalizedExperiment.BundledMeasurementReader();
            var recovered = DynoInterfaceLanguage.RunInBackground(() =>
                FloatingReachInput.PrepareMeasuredCourse(shorter, hand, false, readExample, default))
                .GetAwaiter().GetResult();
            Require(recovered.UsesExampleLayout && recovered.Hand == hand, "Background planner must recover an unsupported connection");
            VerifyLayout(recovered.PreparedCourse(false, main: true));

            region.triangles = Array.Empty<RadialFace>();
            var unknown = new FloatingReachInput(shorter);
            Require(!unknown.Supports(new Vector3(center.x, center.y, -center.z)), "Unknown became supported");
            ExpectUnsupported(unknown);

            foreach (int requested in new[] { 0, 1 })
            {
                string side = requested == 0 ? "left" : "right";
                var insufficient = new Result { affectedSide = side, workflowStatus = "completed", arms = new[] {
                    new Arm { hand = side, workflowStatus = "completed", assumedRegion = new AssumedRegion { status = "insufficient" } } } };
                var example = FloatingReachInput.PrepareMeasuredCourse(insufficient, requested, false,
                    PersonalizedExperiment.BundledMeasurementReader(), default);
                Require(example.UsesExampleLayout && example.Hand == requested, "Example must retain explicit provenance/side");
                VerifyLayout(example.PreparedCourse(false, main: true));
            }
            Debug.Log("VERTICAL_FLOATING_INPUTS_PASS profiles=5 lengths=" + lengths.Count + " recorded + engineering mutation + unknown + insufficient/mirrored examples");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    static void ExpectUnsupported(FloatingReachInput reach)
    {
        try { new FloatingDemoCourse(mainCourse: true, reachPlan: reach); }
        catch (InvalidOperationException error) when (error.GetType().Name == "UnsupportedTransition") { return; }
        throw new Exception("Unsupported vertical connection was accepted");
    }
    internal static void VerifyLayout(FloatingDemoCourse route)
    {
        var baseline = new FloatingDemoCourse(false, true, route.FinalIsland);
        if (route.FinalIsland)
        {
            float previous = route.PersonalizedTransitions.Sum(p => baseline[p.A].position.x - baseline[p.B].position.x);
            Require(Mathf.Abs(route.TranslationFor(route.Count - 1).x) < .00001f, "Final island is not centered on the fixed view");
            Debug.Log($"FINAL_ISLAND_CENTER_PASS previousX={previous:F4} currentX={route.TranslationFor(route.Count - 1).x:F4}");
        }
        foreach (var pair in route.PersonalizedTransitions)
        {
            var delta = route[pair.B].position - route[pair.A].position;
            Require((delta - pair.Offset).magnitude < .00001f && Mathf.Abs(delta.x) < .00001f && Mathf.Abs(delta.z) < .00001f,
                "Challenge moved outside Y");
            Require((pair.Target - pair.Start + Vector3.up * route.ChallengeExtraRise - pair.Offset).magnitude < .00001f, "Measured/applied target mismatch");
            for (float y = 0; y < pair.Target.y - pair.Start.y; y += .0025f)
                Require(route.ReachPlan.Supports(pair.Start + Vector3.up * y), "Unsupported fixed-X/Z interval");
            Require(route.ReachPlan.Supports(pair.Target), "Unsupported original measured target");
            Require(Mathf.Abs(delta.y - (pair.SupportedLength * PersonalizedCourse.ChallengeFraction - PersonalizedCourse.BoundaryReserve + route.ChallengeExtraRise)) < .00001f,
                "Develop boundary reserve changed");
        }
        foreach (var f in route.Facets)
            for (int i = f.First; i < f.First + f.Count; i++)
            {
                Require(((route[i].position - route[f.First].position) - (baseline[i].position - baseline[f.First].position)).magnitude < .00001f,
                    "Authored internal hold edits changed");
                Require((route[i].position - baseline[i].position - route.TranslationFor(i) + baseline.TranslationFor(i)).magnitude < .00001f,
                    "Whole-rock translation mismatch");
            }
        VerifyRock(route);
    }
    static void VerifyRock(FloatingDemoCourse route)
    {
        var baseline = new FloatingDemoCourse(false, true, route.FinalIsland);
        var mesh = route.BuildIslands(route.GoalHeight + .33f);
        var original = baseline.BuildIslands(baseline.GoalHeight + .33f);
        var vertices = mesh.vertices; var before = original.vertices;
        Require(vertices.Length == before.Length, "Authored rock topology changed");
        int offset = 0;
        for (int group = 0; group < route.Facets.Count; group++)
        {
            var rock = Resources.Load<Mesh>($"FloatingRocks/{(route.FinalIsland ? "Upper" : "Lower")}{group:D2}");
            int first = rock.GetSubMesh(0).vertexCount;
            var shift = route.TranslationFor(route.Facets[group].First) - baseline.TranslationFor(route.Facets[group].First);
            for (int v = first; v < rock.vertexCount; v++)
                Require((vertices[offset+v] - before[offset+v] - shift).magnitude < .00001f,
                    "Hold backing did not translate with its complete facet");
            offset += rock.vertexCount;
        }
        UnityEngine.Object.DestroyImmediate(original);
        UnityEngine.Object.DestroyImmediate(mesh);
    }

    // Called by the existing complete-game replay, after normal production fitting.
    static readonly HashSet<int> fitted = new();
    public static int MotionSamples, PurpleGripSamples;
    public static void VerifyRun(ExperimentalClimbRun run)
    {
        if (run?.Layout is not FloatingDemoCourse route) return;
        if (route.FinalIsland && run.Wall != null && run.Wall.IsBuilt)
            Require(Mathf.Abs(run.Wall.SummitLanding.x) < .00001f, "Final landing drifted from fixed view center");
        if (run.VisualsFitted && route.MainCourse && fitted.Add(run.GetInstanceID()))
        {
            var probe = new GameObject("Fitted vertical mount probe").AddComponent<MeshCollider>();
            probe.sharedMesh = route.BuildIslands(route.GoalHeight + .33f);
            var baseline = new FloatingDemoCourse(route.ReachPlan == null && route.LongReach, true,
                route.FinalIsland, !route.HasRopeArrival);
            var original = new GameObject("Original fitted mount probe").AddComponent<MeshCollider>();
            original.sharedMesh = baseline.BuildIslands(baseline.GoalHeight + .33f);
            int corners = 0;
            foreach (var hold in run.Holds)
            {
                if (!run.IsHoldAvailable(run.Holds.IndexOf(hold)) || !route.Purple(run.Holds.IndexOf(hold))) continue;
                var contact = hold.GetComponent<OrientedHoldContact>();
                var b = contact.LocalBounds;
                for (int i = 0; i < 4; i++)
                {
                    var corner = new Vector3((i&1)==0?b.min.x:b.max.x, (i&2)==0?b.min.y:b.max.y, b.max.z);
                    var point = run.MovingRoot.InverseTransformPoint(hold.transform.TransformPoint(corner));
                    Require(probe.Raycast(new Ray(point - Vector3.forward, Vector3.forward), out var hit, 2), "Fitted hold lost rock backing");
                    var before = point - route.TranslationFor(run.Holds.IndexOf(hold)) + baseline.TranslationFor(run.Holds.IndexOf(hold));
                    Require(original.Raycast(new Ray(before - Vector3.forward, Vector3.forward), out var oldHit, 2), "Original hold lost backing");
                    float difference = (point.z - hit.point.z) - (before.z - oldHit.point.z);
                    Require(difference < .001f, $"Fitted mount gap increased run={run.name} hold={run.Holds.IndexOf(hold)} difference={difference}");
                    corners++;
                }
            }
            UnityEngine.Object.DestroyImmediate(original.sharedMesh);
            UnityEngine.Object.DestroyImmediate(original.gameObject);
            UnityEngine.Object.DestroyImmediate(probe.sharedMesh);
            UnityEngine.Object.DestroyImmediate(probe.gameObject);
            Debug.Log($"VERTICAL_FITTED_MOUNTS_PASS {run.name} purpleCorners={corners} gapIncrease<1mm");
        }
        if (run.Summit == null && run.Tutorial == null)
        {
            MotionSamples++;
            if (Enumerable.Range(0, 2).Any(h => run.Motor.Grips.Held(h) >= 0 && route.Purple(run.Motor.Grips.Held(h)))) PurpleGripSamples++;
            Require(Mathf.Abs(run.MovingRoot.localPosition.x) < .00001f && Mathf.Abs(run.MovingRoot.localPosition.z) < .00001f,
                "Ordinary/challenge climbing introduced dynamic X/Z motion");
        }
        if (run.Rope != null)
        {
            VerifyRun(run.Rope.MainRun);
            VerifyRun(run.Rope.StoneRun);
        }
    }
}
