#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using SuperVision.ReachData;

public static class ReachWorkspaceReaderChecks
{
    static void Check(bool value,string text) { if(!value) throw new Exception(text); }
    public static void VerifyBatch()
    {
        try {
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../..","Docs/ReachWorkspaceExamples"));
            var result=ReachWorkspaceReader.ReadFile(Path.Combine(root,"partial/workspace.json"));
            var raw=ReachWorkspaceReader.ReadRaw(File.ReadAllText(Path.Combine(root,"partial/raw.json")));
            Check(result.isSynthetic&&raw.isSynthetic&&result.affectedSide=="right"&&result.GetArm("right").workflowStatus=="notStarted","Partial bilateral metadata");
            var w=result.GetArm("left").workspace;
            Check(w.points.Length==3&&w.links.Length==2&&!w.fullVolumeReconstructed,"Sparse graph");
            Check(ReachWorkspaceReader.Query(w,new Vector3(.015f,-.3f,-.4f),w.frameID).State=="interpolated","Local interpolation");
            Check(ReachWorkspaceReader.Query(w,new Vector3(0,-.3f,-.4f),w.frameID).State=="observed","Observed point");
            Check(ReachWorkspaceReader.Query(w,Vector3.zero,w.frameID).State=="unknown","No convex-hull fill");
            Check(ReachWorkspaceReader.Query(w,new Vector3(8,8,8),w.frameID).State=="excluded","Outlier provenance");
            var world=ReachWorkspaceReader.ToUnityWorld(result,new Position{x=.1f,y=-.3f,z=-.4f},"synthetic-world");
            Check(Vector3.Distance(world,new Vector3(.1f,1,.4f))<.00001f,"Reflection and origin");
            bool refused=false;try{ReachWorkspaceReader.ToUnityWorld(result,new Position(),"new-world");}catch(InvalidDataException){refused=true;}Check(refused,"Registration guard");
            refused=false;try{ReachWorkspaceReader.Read("{\"schemaVersion\":99}");}catch(InvalidDataException){refused=true;}Check(refused,"Version guard");
            var both=ReachWorkspaceReader.ReadFile(Path.Combine(root,"bilateral/workspace.json"));
            Check(both.workflowStatus=="completed"&&both.GetArm("left").completionReasons.Length==3&&both.GetArm("right").completionReasons.Length==3,"Six tasks");
            Debug.Log("[ReachWorkspace] READER VERIFIED: actual Swift JSON, bilateral/partial states, evidence queries, world conversion, version and registration guards. Synthetic data only.");
            AssumedReachRegionChecks.Run(root);
            EditorApplication.Exit(0);
        } catch(Exception e) { Debug.LogException(e);EditorApplication.Exit(1); }
    }
}
#endif
