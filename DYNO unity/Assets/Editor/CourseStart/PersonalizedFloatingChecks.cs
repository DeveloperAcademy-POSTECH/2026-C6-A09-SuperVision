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
            var plan = new FloatingReachInput(data);
            if (plan.Hand != 1 || data.GetArm("left").assumedRegion != null)
                throw new Exception("Expected the recorded right-hand-only fixture");
            foreach (bool final in new[] { false, true })
            {
                var baseline = new FloatingDemoCourse(mainCourse: true, finalIsland: final);
                var route = new FloatingDemoCourse(mainCourse: true, finalIsland: final, reachPlan: plan);
                if (route.PersonalizedTransitions.Count == 0) throw new Exception("No personalized transitions");
                foreach (var pair in route.PersonalizedTransitions)
                {
                    var a = route[pair.A].position;
                    var delta = route[pair.B].position - a;
                    var start = pair.Start;
                    if (pair.Hand != plan.Hand) throw new Exception("Unexpected transition hand");
                    int samples = Mathf.CeilToInt(delta.magnitude / .02f);
                    for (int sample = 0; sample <= samples; sample++)
                        if (!plan.Supports(start + delta * (sample / (float)samples)))
                            throw new Exception("Unsupported personalized transition sample");
                    if (route.FacetFor(pair.A) == route.FacetFor(pair.B))
                        throw new Exception("Challenge must cross facets");
                    Debug.Log($"REACH_PAIR final={final} A={pair.A} B={pair.B} hand={pair.Hand} old={baseline[pair.B].position.y-baseline[pair.A].position.y:F3} new={delta.y:F3} supported={pair.SupportedRise:F3}");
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
