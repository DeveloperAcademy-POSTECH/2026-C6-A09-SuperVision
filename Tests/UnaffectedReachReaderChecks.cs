#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using SuperVision.ReachData;
public static class UnaffectedReachReaderChecks {
    static int count;
    static void Check(bool ok,string name) { if(!ok) throw new Exception(name);count++;Debug.Log("UNAFFECTED READER PASS "+name); }
    public static void Run() {
        try {
            string root=Environment.GetEnvironmentVariable("REACH_UNAFFECTED_FIXTURES");
            if(string.IsNullOrEmpty(root))throw new Exception("REACH_UNAFFECTED_FIXTURES required");
            foreach(string side in new[]{"left","right"}) {
                string healthy=side=="left"?"right":"left";
                string rawJson=File.ReadAllText(Path.Combine(root,side+"-unaffected/raw.json"));
                string resultJson=File.ReadAllText(Path.Combine(root,side+"-unaffected/workspace.json"));
                var raw=ReachWorkspaceReader.ReadRaw(rawJson);var result=ReachWorkspaceReader.Read(resultJson);var model=result.modeledReach;
                Check(raw.schemaVersion==3&&raw.affectedSide==side&&raw.forwardReach.hand==healthy,"role/schema "+side);
                string hiddenJoints=Regex.Replace(rawJson, "\"(wristTracked|middleFingerKnuckleTracked)\"\\s*:\\s*true", "\"$1\":false");
                Check(hiddenJoints!=rawJson,"legacy joint flags found");
                bool refusedLegacy=false;
                try {ReachWorkspaceReader.ReadRaw(hiddenJoints);} catch (InvalidDataException) {refusedLegacy=true;}
                Check(refusedLegacy,"legacy midpoint still requires both joints");
                string palm=Regex.Replace(hiddenJoints, "\"tracking\"\\s*:\\s*\\{", "\"tracking\":{\"positionSource\":\"trackedPalmCenter\",\"positionEstimated\":false,\"trackedKnuckleCount\":2,");
                Check(ReachWorkspaceReader.ReadRaw(palm).forwardReach.recognitionHands[0].tracking.trackedKnuckleCount==2,"tracked palm accepts index and ring with middle joint occluded");
                Check(ReachWorkspaceReader.ReadRaw(palm.Replace("\"trackedKnuckleCount\":2","\"trackedKnuckleCount\":1")).forwardReach.recognitionHands[0].tracking.trackedKnuckleCount==1,"one tracked knuckle supports recognition");
                bool refusedPalm=false;
                try {ReachWorkspaceReader.ReadRaw(palm.Replace("\"trackedKnuckleCount\":2","\"trackedKnuckleCount\":0"));} catch (InvalidDataException) {refusedPalm=true;}
                Check(refusedPalm,"zero knuckles cannot validate a measured palm");
                Check(!raw.forwardReach.maximumExtensionVerified&&raw.forwardReach.forwardDistance>0&&raw.forwardReach.recognitionHands.Length==2,"guided pose, not verified extension");
                Check(Array.TrueForAll(raw.arms,a=>a.observations.Length==0&&a.report==null),"no healthy movement ledger");
                Check(model!=null&&model.hand==healthy&&model.frameID==raw.frame.id&&model.measurementID==raw.forwardReach.id,"model/source identity");
                Check(!model.clinicallyValidated&&!model.fullDirectionalCoverage&&model.points.Length>0,"model evidence and incomplete sampling");
                Check(result.AffectedArm.workflowStatus=="notStarted"&&Array.TrueForAll(result.arms,a=>a.workspace==null&&a.assumedRegion==null),"model is not affected observed workspace");
                var affectedRaw=ReachWorkspaceReader.ReadRaw(File.ReadAllText(Path.Combine(root,side+"-affected/raw.json")));
                var affected=ReachWorkspaceReader.ReadFile(Path.Combine(root,side+"-affected/workspace.json"));
                Check(affected.schemaVersion==2&&affected.modeledReach==null&&affectedRaw.forwardReach==null&&affected.AffectedArm.completionReasons.Length==3,"#69 result unchanged");
                foreach (var file in new[] { "affected", "unaffected" }) {
                    string json = File.ReadAllText(Path.Combine(root, side + "-" + file, "workspace.json"));
                    var range = ReachWorkspaceReader.Read(json).reachRange;
                    bool estimated = file == "unaffected";
                    var points = estimated ? Array.ConvertAll(model.points, p => p.position) :
                                             Array.ConvertAll(affected.AffectedArm.workspace.points, p => p.position);
                    Check(range.hand == (estimated ? healthy : side) && range.frameID == (estimated ? result : affected).frame.id &&
                          range.units == "m" && range.source == (estimated ? "kinematicEstimate" : "observedTrajectory"),
                          "common range provenance " + file);
                    Check(points.Length == range.positions.Length, "common range count");
                    var legacy = ReachWorkspaceReader.Read(json.Replace("\"reachRange\"", "\"unusedLegacyTestField\"")).reachRange;
                    for (int i = 0; i < points.Length; i++)
                        if (!points[i].Vector.Equals(range.positions[i].Vector) || !points[i].Vector.Equals(legacy.positions[i].Vector))
                            throw new InvalidDataException("Common range coordinate mismatch");
                    bool rejected = false;
                    try { ReachWorkspaceReader.Read(json.Replace("\"" + range.source + "\"", "\"wrongSource\"")); }
                    catch (InvalidDataException) { rejected = true; }
                    Check(rejected, "reject inconsistent common range");
                }
                Check(affected.attemptID!=result.attemptID&&affected.sessionID==result.sessionID,"separate attempts/common group");
                foreach(string invalid in new[]{resultJson.Replace("\"clinicallyValidated\" : false","\"clinicallyValidated\" : true"),resultJson.Replace("unaffected-forward-kinematics-v1","affected-three-plane-v1")}) {
                    Check(invalid!=resultJson,"negative control changes JSON");
                    bool refused=false;try{ReachWorkspaceReader.Read(invalid);}catch{refused=true;}
                    Check(refused,"invalid model evidence/protocol rejected");
                }
            }
            Debug.Log("UNAFFECTED READER COMPLETE: "+count+" checks");EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
