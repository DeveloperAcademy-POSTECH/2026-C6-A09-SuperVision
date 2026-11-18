using System;
using System.Collections.Generic;
using System.Linq;
using SuperVision.Climbing;
using SuperVision.ReachData;
using System.IO;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class HoldLayoutAudit
{
    const string Key="HoldLayoutAudit";
    const int CrossHoldPlacementSlot=5;
    static readonly List<ExperimentalClimbRun> stages=new List<ExperimentalClimbRun>();
    static double deadline;
    static HoldLayoutAudit(){if(SessionState.GetBool(Key,false))Attach();}
    static void Attach(){deadline=EditorApplication.timeSinceStartup+120;EditorApplication.update+=Tick;}
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera=new GameObject("Camera").AddComponent<Camera>();camera.tag="MainCamera";
        camera.gameObject.AddComponent<AudioListener>();
        SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;
    }
    static ExperimentalClimbRun Build(FloatingDemoCourse route,string name)
    {
        var root=new GameObject(name);var moving=new GameObject("Moving rock").transform;moving.SetParent(root.transform,false);
        var run=root.AddComponent<ExperimentalClimbRun>();
        run.Initialize(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab"),moving,route);
        var wallRoot=new GameObject("Wall");wallRoot.transform.SetParent(moving,false);
        var wall=wallRoot.AddComponent<ClimbBackdropView>();
        if(route.MainCourse)wall.BuildStageHolds(route,route.GoalHeight+.33f);
        else{wall.Demo=DemoTerrain.Islands;wall.Configure(run,new CliffStyle(),true);}
        run.EnableSummit(wall);
        return run;
    }
    public static float Separation(OrientedHoldContact ordinary,WideHoldSurface bar)
    {
        float distance=float.PositiveInfinity;
        var b=ordinary.LocalBounds;
        for(int x=0;x<3;x++)for(int y=0;y<3;y++)for(int z=0;z<2;z++)
        {
            var p=new Vector3(Mathf.Lerp(b.min.x,b.max.x,x*.5f),Mathf.Lerp(b.min.y,b.max.y,y*.5f),z==0?b.min.z:b.max.z);
            distance=Mathf.Min(distance,bar.Distance(ordinary.transform.TransformPoint(p)));
        }
        for(int i=0;i<=40;i++)distance=Mathf.Min(distance,ordinary.Distance(bar.FrontPoint(i/40f)));
        return distance;
    }
    static void AuditBacking(ExperimentalClimbRun run)
    {
        var route=(FloatingDemoCourse)run.Layout;
        bool generated=route.MainCourse;
        var mesh=generated?route.BuildIslands(route.Bounds.max.y+.45f):run.Wall.SurfaceMesh;
        var probe=new GameObject("Backing audit").AddComponent<MeshCollider>();
        probe.transform.SetParent(generated?run.MovingRoot:run.Wall.transform,false);
        probe.sharedMesh=mesh;
        int count=0,missing=0,floating=0,buried=0;
        try {
            var holders=run.Holds.Where(h=>h.gameObject.activeSelf).Select(h=>h.GetComponent<OrientedHoldContact>()).ToList();
            if(!route.MainCourse || route.HasRopeArrival)
                foreach(var bar in new[]{run.Wall.TutorialHold,run.Wall.SummitHold})
                    if(bar!=null)holders.Add(bar.GetComponent<OrientedHoldContact>());
            foreach(var c in holders) {
                count++;
                string id=c.GetComponent<ClimbingHold>()?.HoldId ?? "LongHold";
                var b=c.LocalBounds;
                var back=b.center;back.z=b.max.z;
                var front=b.center;front.z=b.min.z;
                var backWorld=c.transform.TransformPoint(back);
                if(!probe.Raycast(new Ray(backWorld-run.transform.forward,run.transform.forward),out var hit,2)) {
                    missing++;Debug.Log($"BACKING_MISSING {run.name} {id}");continue;
                }
                float gap=Vector3.Dot(hit.point-backWorld,run.transform.forward);
                float exposure=Vector3.Dot(hit.point-c.transform.TransformPoint(front),run.transform.forward);
                if(gap>.005f)floating++;
                if(exposure<.005f)buried++;
                Debug.Log($"BACKING_SAMPLE {run.name} {id} gap={gap:F4} exposed={exposure:F4}");
            }
            Debug.Log($"BACKING_SUMMARY {run.name} count={count} missing={missing} floatingOver5mm={floating} exposedUnder5mm={buried}");
            if(missing>0 || floating>0 || buried>0)throw new Exception("Hold backing clearance failed "+run.name);
        } finally {UnityEngine.Object.DestroyImmediate(probe.gameObject);if(generated)UnityEngine.Object.DestroyImmediate(mesh);}
    }
    static void Tick()
    {
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Audit timeout");
            if(!EditorApplication.isPlaying)return;
            if(stages.Count==0){stages.Add(Build(new FloatingDemoCourse(mainCourse:true,approachStone:true),"DepartureStone"));stages.Add(Build(new FloatingDemoCourse(),"Tutorial"));stages.Add(Build(new FloatingDemoCourse(mainCourse:true),"Lower"));stages.Add(Build(new FloatingDemoCourse(mainCourse:true,finalIsland:true),"Upper"));
                foreach(int height in new[]{145,155,165,175,185}) {
                    var json=File.ReadAllText($"../Native/Assets/ReleaseGameProfiles/height-{height}-left.json");
                    var data=ReachWorkspaceReader.Read(json);
                    var plan=FloatingReachInput.ForMeasuredCourse(data,0,()=>json);
                    plan.PrepareCourses(false,default);
                    foreach(bool final in new[]{false,true}) stages.Add(Build(plan.PreparedCourse(false,main:true,final:final),$"Measured{height}-{final}"));
                }
                return;}
            if(stages.Any(r=>!r.VisualsFitted || !r.Wall.IsBuilt))return;
            foreach(var run in stages)
            {
                AuditBacking(run);
                if(run.Layout is FloatingDemoCourse arrival && arrival.HasRopeArrival &&
                   (run.Wall.TutorialHold!=null || !run.IsHoldAvailable(0) || !run.Holds[CrossHoldPlacementSlot].IsCrossHold))
                    throw new Exception("Main jump/rope ingress replacement missing "+run.name);
                foreach(var bar in new[]{run.Wall.TutorialHold,run.Wall.SummitHold})
                {
                    if(bar==null)continue;
                    float closest=float.PositiveInfinity;int index=-1;
                    for(int i=0;i<run.Count;i++)
                    {
                        if(!run.IsHoldAvailable(i))continue;
                        float gap=Separation(run.Holds[i].GetComponent<OrientedHoldContact>(),bar);
                        if(gap<closest){closest=gap;index=i;}
                        if(gap<.060f)throw new Exception($"HOLD_OVERLAP {run.name} ordinary={i} gap={gap:F4}");
                    }
                    Debug.Log($"HOLD_BAR_CLEARANCE {run.name} y={bar.transform.position.y:F3} nearest={index} gap={closest:F4}");
                }
                VerticalFloatingChecks.VerifyRun(run);
                var route=(FloatingDemoCourse)run.Layout;
                for(int i=0;i<run.Count;i++)if(run.Holds[i].IsCrossHold) {
                    if(route.GoalHeight-route[i].position.y<1.35f)throw new Exception("Insufficient cross headroom "+run.name);
                    Debug.Log($"CROSS_CLEARANCE {run.name} index={i} facetTop={route.FacetFor(i).Top:F3} y={route[i].position.y:F3} remainingFacet={route.FacetFor(i).Top-route[i].position.y:F3} remainingGoal={route.GoalHeight-route[i].position.y:F3}");
                }
            }
            SessionState.EraseBool(Key);Debug.Log("HOLD_LAYOUT_AUDIT_COMPLETE");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);SessionState.EraseBool(Key);EditorApplication.Exit(1);}
    }
}
