#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using SuperVision.ReachData;

// Run only in an isolated Unity project with production readers and actual Swift fixtures.
public static class ReachSingleJointReaderChecks {
    static int count;
    static void Check(bool value,string label) {if(!value)throw new Exception(label);count++;Debug.Log("PASS "+label);}
    static string Metadata(string json,string source,bool estimated) {
        json=Regex.Replace(json,"\"jointMethod\"\\s*:\\s*\"wrist-middleFingerKnuckle midpoint\"","\"jointMethod\":\""+source+"\"");
        return Regex.Replace(json,"\"tracking\"\\s*:\\s*\\{","\"tracking\":{\"positionSource\":\""+source+"\",\"positionEstimated\":"+(estimated?"true":"false")+",");
    }
    static Observation First(RawRecord raw) {foreach(var arm in raw.arms)foreach(var o in arm.observations)if(o.inclusion=="observed")return o;throw new Exception("No observed fixture point");}
    static void Refuse(string json,string label) {bool refused=false;try{ReachWorkspaceReader.ReadRaw(json);}catch{refused=true;}Check(refused,label);}
    public static void Run() {
        try {
            string root=Environment.GetEnvironmentVariable("REACH_SINGLE_JOINT_FIXTURES");
            string json=File.ReadAllText(Path.Combine(root,"final/raw.json"));
            var legacy=ReachWorkspaceReader.ReadRaw(json);
            Check(First(legacy).jointMethod=="wrist-middleFingerKnuckle midpoint","existing affected midpoint raw remains readable");
            foreach(string source in new[]{"wrist","middleFingerKnuckle"}) {
                string single=Metadata(json,source,false);var decoded=ReachWorkspaceReader.ReadRaw(single);var o=First(decoded);
                Check(o.jointMethod==source&&o.tracking.positionSource==source&&!o.tracking.positionEstimated,"actual single joint provenance "+source);
                Refuse(single.Replace("\"positionSource\":\""+source+"\"","\"positionSource\":\"unknown-joint\""),"unknown source rejected "+source);
                Refuse(single.Replace("\"jointMethod\":\""+source+"\"","\"jointMethod\":\"wrist-middleFingerKnuckle midpoint\""),"mismatched source/method rejected "+source);
                string estimated=Metadata(json,source,true);
                Refuse(estimated,"estimate cannot masquerade as observed "+source);
                estimated=Regex.Replace(estimated,"\"inclusion\"\\s*:\\s*\"observed\"","\"inclusion\":\"excluded\"");
                var excluded=ReachWorkspaceReader.ReadRaw(estimated);
                bool found=false;foreach(var arm in excluded.arms)foreach(var point in arm.observations)if(point.tracking!=null&&point.tracking.positionEstimated)found|=point.inclusion=="excluded";
                Check(found,"display-only estimate remains excluded "+source);
            }
            string palm=Metadata(json,"trackedPalmCenter",false)
                .Replace("\"positionSource\":\"trackedPalmCenter\"", "\"trackedKnuckleCount\":2,\"positionSource\":\"trackedPalmCenter\"");
            var validPalm=First(ReachWorkspaceReader.ReadRaw(palm));
            Check(validPalm.tracking.trackedKnuckleCount==2 && validPalm.jointMethod=="trackedPalmCenter","two-knuckle palm records remain readable");
            Check(First(ReachWorkspaceReader.ReadRaw(palm.Replace("\"trackedKnuckleCount\":2", "\"trackedKnuckleCount\":1"))).tracking.trackedKnuckleCount==1,"single-knuckle palm is readable");
            Refuse(palm.Replace("\"trackedKnuckleCount\":2", "\"trackedKnuckleCount\":0"),"missing observed knuckles");
            Refuse(palm.Replace("\"trackedKnuckleCount\":2,", ""),"missing palm joint count rejected");
            Refuse(palm.Replace("\"positionEstimated\":false", "\"positionEstimated\":true"),"predicted palm cannot be observed");
            var workspace=ReachWorkspaceReader.ReadFile(Path.Combine(root,"final/workspace.json"));
            Check(workspace.AffectedArm.workspace.points.Length>0,"derived affected workspace remains readable");
            string v1=Regex.Replace(json,"\"schemaVersion\"\\s*:\\s*2,","\"schemaVersion\":1,",RegexOptions.None);
            v1=Regex.Replace(v1,"\"measurementProtocol\"\\s*:\\s*\"affected-three-plane-v1\",","");
            v1=Regex.Replace(v1,"\"workflowStatus\"\\s*:\\s*\"completed\"","\"workflowStatus\":\"inProgress\"");
            Check(ReachWorkspaceReader.ReadRaw(v1).schemaVersion==1,"legacy v1 raw compatibility");
            Debug.Log("SINGLE JOINT READER COMPLETE: "+count+" checks");EditorApplication.Exit(0);
        } catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
