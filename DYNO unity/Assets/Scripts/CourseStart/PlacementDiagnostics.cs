#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
using System;
using System.IO;
using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using SuperVision.MountainMinimap;

namespace SuperVision.CourseStart
{
    // Observation only. Never changes tracking, transforms, commands, or game state.
    [DefaultExecutionOrder(1000)]
    public sealed class PlacementDiagnostics : MonoBehaviour
    {
        [Serializable] public sealed class PoseRecord
        {
            public bool present;
            public int instance, parent;
            public Vector3 position, localPosition, scale;
            public Quaternion rotation, localRotation;
            public static PoseRecord Read(Transform t) => t == null ? new PoseRecord() : new PoseRecord {
                present=true, instance=t.GetInstanceID(), parent=t.parent != null ? t.parent.GetInstanceID() : 0,
                position=t.position, localPosition=t.localPosition, rotation=t.rotation,
                localRotation=t.localRotation, scale=t.lossyScale
            };
        }
        [Serializable] public sealed class Record
        {
            public int schema=2, frame, visit, command, sampleSequence;
            public double time;
            public string utc, reason, phase, version, platform, originMode;
            public string diagnosticBuild="pose-readiness-v5-capture-monitor-separated";
            public string unityBuildGuid;
            public CoursePoseReadiness.Evidence poseEvidence;
            public bool legacyHeadValid, placementPoseReady;
            public bool simulatedInput;
            public bool headDeviceValid, trackedAvailable, headTracked, stateAvailable, positionAvailable, rotationAvailable;
            public uint trackingState;
            public Vector3 devicePosition;
            public Quaternion deviceRotation;
            public bool immersiveReady, backdropBuilt, visualsFitted, floorTracked;
            public float cameraYOffset, wallDepth, motorHeight, progress, trackedFloorY, courseGroundY, cliffFloorY;
            public PoseRecord head, cameraParent, xrOrigin, course, scenery, environment, minimap;
            public Vector3 headInCourse, firstHoldInHead;
            public bool hasFirstHold;
        }
        static PlacementDiagnostics active;
        StreamWriter writer;
        int visit, count;
        double nextSample, until, lastFlush;
        string previousPhase;
        bool previousReady;
        public string OutputPath { get; private set; }
        public int RecordCount => count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_EDITOR
            if (Environment.GetEnvironmentVariable("DYNO_PLACEMENT_DIAGNOSTICS") != "1") return;
#endif
            if (active != null) return;
            var obj = new GameObject("Placement diagnostic observer");
            DontDestroyOnLoad(obj);
            obj.AddComponent<PlacementDiagnostics>();
        }
        void Awake()
        {
            if (active != null) { enabled=false; return; }
            active=this;
            try {
                var folder=Path.Combine(Application.persistentDataPath,"PlacementDiagnostics");
                Directory.CreateDirectory(folder);
                OutputPath=Path.Combine(folder,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".jsonl");
                writer=new StreamWriter(OutputPath,false);
                until=Time.realtimeSinceStartupAsDouble+20;
                Write("observer-start",0);
                Debug.Log("[PlacementDiagnostics] Recording to "+OutputPath);
            } catch(Exception e) { Fail(e); }
        }
        public static void Mark(string reason, int command=0)
        {
            if(active==null || active.writer==null)return;
            if(reason=="prepare-begin")active.visit++;
            active.until=Time.realtimeSinceStartupAsDouble+20;
            active.Write(reason,command);
        }
        public static Record Capture(string reason, int visit=0, int command=0)
        {
            var c=FindFirstObjectByType<DevelopmentCourseController>();
            var view=c != null ? c.courseView : null;
            var run=view != null ? view.ClimbRun : null;
            var head=Camera.main != null ? Camera.main.transform : null;
            var origin=head != null ? head.GetComponentInParent<XROrigin>() : null;
            var map=c != null ? c.GetComponent<MountainMapPublisher>() : null;
            var floor=CourseHeadSample.Read();
            var device=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            var r=new Record { frame=Time.frameCount, time=Time.realtimeSinceStartupAsDouble,
                utc=DateTime.UtcNow.ToString("O"), reason=reason, visit=visit, command=command,
                version=Application.version, unityBuildGuid=Application.buildGUID, platform=Application.platform.ToString(), phase=c != null ? c.CurrentPhase.ToString() : "NoController",
                headDeviceValid=device.isValid, head=PoseRecord.Read(head), cameraParent=PoseRecord.Read(head != null ? head.parent : null),
                xrOrigin=PoseRecord.Read(origin != null ? origin.transform : null), originMode=origin != null ? origin.CurrentTrackingOriginMode.ToString() : "Missing",
                cameraYOffset=origin != null ? origin.CameraYOffset : 0,
                course=PoseRecord.Read(run != null ? run.transform : null),
                scenery=PoseRecord.Read(view != null && view.Backdrop != null ? view.Backdrop.transform.parent : null),
                environment=PoseRecord.Read(view != null ? view.EnvironmentRoot : null), minimap=PoseRecord.Read(map != null ? map.MapRoot : null),
                backdropBuilt=view != null && view.Backdrop != null && view.Backdrop.IsBuilt,
                wallDepth=view != null && view.Backdrop != null ? view.Backdrop.FrontDepth : 0,
                floorTracked=floor.hasFloor, trackedFloorY=floor.floorY,
                courseGroundY=view != null ? view.GroundWorldY : 0,
                cliffFloorY=view != null && view.Backdrop != null && view.Backdrop.IsBuilt
                    ? view.Backdrop.transform.TransformPoint(view.Backdrop.FloorReference).y : 0,
                visualsFitted=run != null && run.VisualsFitted, simulatedInput=run != null && run.UsedSimulatedInput,
                motorHeight=run != null && run.Motor != null ? run.Motor.Height : 0,
                progress=run != null && run.Motor != null ? run.ProgressFraction : 0
            };
            r.trackedAvailable=device.TryGetFeatureValue(CommonUsages.isTracked,out r.headTracked);
            r.stateAvailable=device.TryGetFeatureValue(CommonUsages.trackingState,out InputTrackingState state);r.trackingState=(uint)state;
            r.positionAvailable=device.TryGetFeatureValue(CommonUsages.devicePosition,out r.devicePosition);
            r.rotationAvailable=device.TryGetFeatureValue(CommonUsages.deviceRotation,out r.deviceRotation);
            r.legacyHeadValid=r.headDeviceValid&&r.headTracked&&(!r.stateAvailable||(r.trackingState&3)==3);
            var poseDriver=head!=null?head.GetComponent<CoursePoseReadiness>():null;
            if(poseDriver!=null) {
                r.placementPoseReady=poseDriver.TryGetPlacementPose(out _,out _);
                // Copy: the live evidence is updated on later input/render callbacks.
                r.poseEvidence=JsonUtility.FromJson<CoursePoseReadiness.Evidence>(JsonUtility.ToJson(poseDriver.CaptureEvidence()));
            }
#if UNITY_VISIONOS && !UNITY_EDITOR
            r.immersiveReady=UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady();
#endif
            if(head != null && run != null) {
                r.headInCourse=run.transform.InverseTransformPoint(head.position);
                if(run.Holds.Count>0 && run.Holds[0]!=null) { r.hasFirstHold=true;r.firstHoldInHead=head.InverseTransformPoint(run.Holds[0].transform.position); }
            }
            return r;
        }
        void LateUpdate()
        {
            if(writer==null || count>=6000)return;
            var now=Time.realtimeSinceStartupAsDouble;
            if(now<nextSample)return;
            nextSample=now+.1;
            try {
                var r=Capture("sample",visit);
                if(r.phase!=previousPhase || r.immersiveReady!=previousReady) {
                    r.reason="phase-or-space-change";until=now+20;
                    previousPhase=r.phase;previousReady=r.immersiveReady;
                    Append(r,true);
                } else if(now<until) Append(r,false);
            } catch(Exception e) { Fail(e); }
        }
        void Write(string reason,int command)
        {
            if(writer==null || count>=6000)return;
            try { Append(Capture(reason,visit,command),true); } catch(Exception e) { Fail(e); }
        }
        void Append(Record r,bool flush)
        {
            r.sampleSequence=++count;
            writer.WriteLine(JsonUtility.ToJson(r));
            if(flush || r.time-lastFlush>1) { writer.Flush();lastFlush=r.time; }
        }
        void OnApplicationPause(bool paused) { Write(paused?"application-paused":"application-resumed",0); }
        void OnApplicationQuit() { Write("application-quit",0);Close(); }
        void OnDestroy() { Close();if(active==this)active=null; }
        void Close() { try { writer?.Dispose(); } catch { } writer=null; }
        void Fail(Exception e) { Debug.LogWarning("[PlacementDiagnostics] Observer disabled: "+e.GetType().Name);Close(); }
    }
}
#endif
