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
            Check(final.workflowStatus=="completed"&&Array.TrueForAll(finalRaw.arms,a=>a.report.completed&&a.report.routes.Length==3),"final contains six completed routes");
            Check(Array.TrueForAll(final.arms,a=>a.workspace!=null&&a.workspace.points.Length>0),"final has both measured workspaces");
            bool refused=false;
            try { ReachWorkspaceReader.Read(finalJson.Substring(0,finalJson.Length/2)); } catch { refused=true; }
            Check(refused,"truncated workspace rejected");
            refused=false; try { ReachWorkspaceReader.ReadRaw("{}"); } catch { refused=true; }
            Check(refused,"invalid raw header rejected");
            // Both independently valid files belong to DIFFERENT committed revisions.
            // Reader APIs parse a file, not current.json/state.json or a transaction pair.
            Check(cpRaw.workflowStatus != final.workflowStatus && cpRaw.attemptID == final.attemptID,
                  "cross-revision pair accepted independently (no pair-validation API)");
            Debug.Log("AUDIT RISK: valid-looking data tampering/revision mixup requires native store hash validation; Reader alone does not validate state.json.");
            Debug.Log("REACH DATA FLOW AUDIT READER COMPLETE: "+passes+" checks, synthetic Swift-produced files; device NOT TESTED");
            EditorApplication.Exit(0);
        } catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
#endif
