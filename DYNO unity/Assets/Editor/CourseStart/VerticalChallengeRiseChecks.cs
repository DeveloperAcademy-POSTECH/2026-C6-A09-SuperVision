using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using SuperVision.ExperimentalClimb;
using SuperVision.ReachData;

public static class VerticalChallengeRiseChecks
{
    [Serializable] class Link { public int b; public Vector3 start,target,offset; public float supported; }
    [Serializable] class Route { public string name; public Vector3[] holds; public int[] arrivals; public Link[] links; }
    [Serializable] class Snapshot { public Route[] routes; }
    static string SnapshotPath => Path.GetFullPath("../Tests/Fixtures/VerticalChallengeRise/before.json");
    static IEnumerable<(string Name, FloatingDemoCourse Course)> Courses()
    {
        foreach (bool longer in new[] { false,true }) foreach (bool final in new[] { false,true })
        {
            yield return ($"unmeasured-{longer}-{final}", new FloatingDemoCourse(longer,true,final));
            foreach (int height in new[] {145,155,165,175,185})
            {
                var input=ReachWorkspaceReader.Read(File.ReadAllText($"../Native/Assets/ReleaseGameProfiles/height-{height}-left.json"));
                yield return ($"height{height}-{longer}-{final}",new FloatingDemoCourse(longer,true,final,reachPlan:new FloatingReachInput(input)));
            }
            var recorded=ReachWorkspaceReader.Read(PersonalizedExperiment.ReadBundledMeasurement());
            yield return ($"recorded-{longer}-{final}",new FloatingDemoCourse(longer,true,final,reachPlan:new FloatingReachInput(recorded)));
            var synthetic=ReachWorkspaceReader.Read(Resources.Load<TextAsset>("GeneratedWorkspaces/wide").text);
            yield return ($"synthetic-{longer}-{final}",new FloatingDemoCourse(longer,true,final,reachPlan:new FloatingReachInput(synthetic)));
        }
    }
    public static void Run()
    {
        try
        {
            var before=JsonUtility.FromJson<Snapshot>(File.ReadAllText(SnapshotPath));int routes=0,links=0,outside=0;
            foreach(var entry in Courses())
            {
                var old=before.routes.Single(r=>r.name==entry.Name);var course=entry.Course;
                for(int i=0;i<course.Count;i++)
                {
                    var expected=old.holds[i]+Vector3.up*(.20f*old.arrivals.Count(b=>b<=i));
                    if((course[i].position-expected).magnitude>.00002f)throw new Exception("Unexpected rise or X/Z change "+entry.Name+" hold="+i);
                }
                foreach(var p in course.PersonalizedTransitions)
                {
                    var previous=old.links.Single(l=>l.b==p.B);
                    if((p.Start-previous.start).magnitude>.00001f || (p.Target-previous.target).magnitude>.00001f || Mathf.Abs(p.SupportedLength-previous.supported)>.00001f)
                        throw new Exception("Measured evidence changed "+entry.Name);
                    if((p.Offset-previous.offset-Vector3.up*.20f).magnitude>.00002f)throw new Exception("Not exactly +20cm "+entry.Name);
                    if(!course.ReachPlan.Supports(p.Target))throw new Exception("Original measured target lost support");
                    if(!course.ReachPlan.Supports(p.Start+p.Offset))outside++;
                    links++;
                }
                routes++;
            }
            Debug.Log($"CHALLENGE_RISE_PASS routes={routes} measuredLinks={links} gameTargetsOutsideMeasuredSupport={outside}");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
