#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using SuperVision.ReachData;

public static class AssumedReachRegionChecks {
    [Serializable] sealed class QueryCase { public string hand,state,relation,armState;public Position position;public bool contracted;public float radialLimit; }
    [Serializable] sealed class Cases {public QueryCase[] cases;}
    static void Check(bool condition,string text) {if(!condition) throw new Exception(text);}
    public static void ExportBatch() {
        try {
            Run(Path.GetFullPath(Path.Combine(Application.dataPath,"../..","Docs/ReachWorkspaceExamples")));
            ReachUnityParityChecks.ExportParityBatch();
        } catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Run(string examples) {
        var folder=Path.Combine(examples,"assumed");
        var result=ReachWorkspaceReader.ReadFile(Path.Combine(folder,"workspace.json"));
        var raw=ReachWorkspaceReader.ReadRaw(File.ReadAllText(Path.Combine(folder,"raw.json")));
        Check(raw.isSynthetic&&result.isSynthetic,"Synthetic region fixture");
        foreach(var hand in new[]{"left","right"}) {
            var region=result.GetArm(hand).assumedRegion;
            Check(region!=null&&region.status=="partialCandidate"&&region.triangles.Length>0&&!region.maximumExtensionVerified&&!region.fullDirectionalCoverage,"Independent partial model");
            Check(region.parameters.inwardMargin==.03f,"Engineering contraction");
        }
        var incomplete=ReachWorkspaceReader.ReadFile(Path.Combine(folder,"incomplete/workspace.json"));
        foreach(var a in incomplete.arms) {
            Check(a.assumedRegion.status=="insufficient"&&a.assumedRegion.center==null&&a.assumedRegion.fitDiagnostics==null,"Insufficient data must not acquire zero-filled center/diagnostics");
            Check(AssumedReachRegionReader.Query(a.assumedRegion,Vector3.zero,incomplete.frame.id).State=="unknown","Insufficient data produces no candidate");
        }
        var cases=JsonUtility.FromJson<Cases>(File.ReadAllText(Path.Combine(folder,"query-cases.json")));
        foreach(var c in cases.cases) {
            var arm=result.GetArm(c.hand);var p=c.position.Vector;
            var region=AssumedReachRegionReader.Query(arm.assumedRegion,p,result.frame.id,c.contracted);
            var prepared=new AssumedReachRegionReader.PreparedQueries(arm.assumedRegion).Query(p,result.frame.id,c.contracted);
            Check(prepared.State==region.State&&prepared.Relation==region.Relation&&prepared.AngularBoundary==region.AngularBoundary&&prepared.RadialLimit==region.RadialLimit&&prepared.RadiusFromCenter==region.RadiusFromCenter&&string.Join(",",prepared.ObservationIDs)==string.Join(",",region.ObservationIDs),"Prepared/static geometry and evidence parity");
            var combined=AssumedReachRegionReader.QueryArm(arm,p,result.frame.id,c.contracted);
            Check(region.State==c.state&&region.Relation==c.relation&&combined.State==c.armState,"Swift/C# state parity: "+c.hand+" "+c.relation);
            if(region.RadialLimit.HasValue) Check(Mathf.Abs(region.RadialLimit.Value-c.radialLimit)<.0001f,"Swift/C# radial limit parity");
        }
        var missingPosition=File.ReadAllText(Path.Combine(examples,"partial/raw.json")).Replace("\"position\":{\"x\":8,\"y\":8,\"z\":8},","");
        var absent=ReachWorkspaceReader.ReadRaw(missingPosition);
        Check(absent.arms[0].observations[3].position==null&&absent.arms[0].observations[0].boundaryContext==null&&absent.arms[0].report==null,"Missing legacy fields stay null, never zero objects");
        var missingExcluded=File.ReadAllText(Path.Combine(examples,"partial/workspace.json")).Replace("\"position\":{\"x\":8,\"y\":8,\"z\":8},","");
        Check(ReachWorkspaceReader.Read(missingExcluded).GetArm("left").workspace.excluded[0].position==null,"Missing excluded location stays null");
        var oldRaw=ReachWorkspaceReader.ReadRaw(File.ReadAllText(Path.Combine(examples,"bilateral/raw.json")));
        Check(Array.Exists(oldRaw.arms[0].observations,o=>o.position==null),"Legacy tracking gaps preserved");
        var legacy=ReachWorkspaceReader.ReadFile(Path.Combine(examples,"partial/workspace.json"));
        Check(legacy.GetArm("left").assumedRegion==null,"Legacy data cannot gain an assumed region");
        bool refused=false;try {AssumedReachRegionReader.Query(result.GetArm("left").assumedRegion,Vector3.zero,"wrong-frame");}catch(InvalidDataException){refused=true;}
        Check(refused,"Assumed frame guard");
        var position=new Position{x=.1f,y=-.3f,z=-.4f};
        var converted=ReachWorkspaceReader.ToUnityWorld(result,position,"synthetic-assumed-world");
        Check(Vector3.Distance(converted,new Vector3(.1f,1,.4f))<.00001f,"Existing coordinate transform");
        var back=ReachWorkspaceReader.FromUnityWorld(result,converted,"synthetic-assumed-world");
        Check(Vector3.Distance(back,position.Vector)<.00001f,"Inverse world transform");
        foreach(var c in cases.cases) {
            var world=ReachWorkspaceReader.ToUnityWorld(result,c.position,"synthetic-assumed-world");
            Check(AssumedReachRegionReader.QueryUnityWorld(result,c.hand,world,"synthetic-assumed-world",c.contracted).State==c.armState,"World/local query parity");
        }
        var regionToShrink=result.GetArm("left").assumedRegion;
        regionToShrink.parameters.inwardMargin=10;
        Check(AssumedReachRegionReader.Query(regionToShrink,regionToShrink.center.Vector,result.frame.id).State=="unknown","No negative-radius candidate after contraction");
        Debug.Log("[AssumedReachRegion] VERIFIED: both arms, "+cases.cases.Length+" Swift/C# query cases, radial margins, observed-vs-assumed evidence, legacy JSON and frame guard. Synthetic only.");
    }
}
#endif
