#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using SuperVision.ReachData;

// Copy this test ONLY to Assets/Editor in an isolated Unity project containing the
// production Reader. Fixtures must be actual Swift audit output, not hand-written JSON.
public static class ReachDataFlowReaderAudit
{
    [Serializable] sealed class Revision { public string revision; }
    static int passes;
    static void Check(bool good, string label) {
        if (!good) throw new Exception(label);
        passes++; Debug.Log("AUDIT PASS " + label);
    }
    public static void Run()
    {
        try {
            string root = Environment.GetEnvironmentVariable("REACH_AUDIT_UNITY_FIXTURES");
            if (string.IsNullOrEmpty(root)) throw new Exception("Set REACH_AUDIT_UNITY_FIXTURES to audit output/unity");
            string cpRawJson = File.ReadAllText(Path.Combine(root,"checkpoint/raw.json"));
            string cpJson = File.ReadAllText(Path.Combine(root,"checkpoint/workspace.json"));
            string finalRawJson = File.ReadAllText(Path.Combine(root,"final/raw.json"));
            string finalJson = File.ReadAllText(Path.Combine(root,"final/workspace.json"));
            var cpRaw = ReachWorkspaceReader.ReadRaw(cpRawJson);
            var cp = ReachWorkspaceReader.Read(cpJson);
            var finalRaw = ReachWorkspaceReader.ReadRaw(finalRawJson);
            var final = ReachWorkspaceReader.Read(finalJson);
            Check(cpRaw.workflowStatus == "inProgress" && cp.workflowStatus == "inProgress", "checkpoint not final");
            Check(Array.TrueForAll(cp.arms,a=>a.workspace==null&&a.assumedRegion==null),"checkpoint has no derived geometry");
            Check(final.workflowStatus=="completed"&&Array.TrueForAll(finalRaw.arms,a=>a.hand==finalRaw.affectedSide ? a.report!=null&&a.report.completed&&a.report.routes.Length==3 : a.report==null&&a.observations.Length==0&&a.workflowStatus=="notStarted"),"final contains only three affected completed routes");
            Check(Array.TrueForAll(final.arms,a=>a.hand==final.affectedSide ? a.workspace!=null&&a.workspace.points.Length>0 : a.workspace==null&&a.completionReasons.Length==0),"final has only affected measured workspace");
            bool refused=false;
            try { ReachWorkspaceReader.Read(finalJson.Substring(0,finalJson.Length/2)); } catch { refused=true; }
            Check(refused,"truncated workspace rejected");
            refused=false; try { ReachWorkspaceReader.ReadRaw("{}"); } catch { refused=true; }
            Check(refused,"invalid raw header rejected");
            // Both independently valid files belong to DIFFERENT committed revisions.
            // Reader APIs parse a file, not current.json/state.json or a transaction pair.
            Check(cpRaw.workflowStatus != final.workflowStatus && cpRaw.attemptID == final.attemptID,
                  "cross-revision pair accepted independently (no pair-validation API)");
            Check(final.schemaVersion==2&&final.measurementProtocol=="affected-three-plane-v1"&&finalRaw.measurementProtocol==final.measurementProtocol,"new protocol envelope");
            foreach(string mutated in new[]{finalJson.Replace("affected-three-plane-v1","future-protocol"),finalJson.Replace("\"schemaVersion\" : 2","\"schemaVersion\" : 1")}) {
                Check(mutated!=finalJson,"negative control changes JSON");
                refused=false;try {ReachWorkspaceReader.Read(mutated);}catch {refused=true;}
                Check(refused,"unsupported protocol/version combination rejected");
            }
            string automatic=Environment.GetEnvironmentVariable("REACH_AUTOMATIC_FIXTURES");
            if(!string.IsNullOrEmpty(automatic)) foreach(string side in new[]{"left","right"}) {
                string folder=Directory.GetDirectories(Path.Combine(automatic,"records-"+side))[0];
                string revision=JsonUtility.FromJson<Revision>(File.ReadAllText(Path.Combine(folder,"current.json"))).revision;
                var selected=ReachWorkspaceReader.ReadFile(Path.Combine(folder,revision,"workspace.json"));
                var selectedRaw=ReachWorkspaceReader.ReadRaw(File.ReadAllText(Path.Combine(folder,revision,"raw.json")));
                var healthy=selected.GetArm(side=="left"?"right":"left");
                Check(selected.affectedSide==side&&selected.AffectedArm.completionReasons.Length==3&&healthy.workflowStatus=="notStarted"&&healthy.workspace==null,"automatic affected-only "+side);
                Check(Array.TrueForAll(selectedRaw.arms,a=>a.hand==side ? a.report!=null&&a.report.routes.Length==3 : a.report==null&&a.observations.Length==0),"automatic raw "+side);
            }
            Debug.Log("AUDIT RISK: valid-looking data tampering/revision mixup requires native store hash validation; Reader alone does not validate state.json.");
            Debug.Log("REACH DATA FLOW AUDIT READER COMPLETE: "+passes+" checks, synthetic Swift-produced files; device NOT TESTED");
            EditorApplication.Exit(0);
        } catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
#endif
