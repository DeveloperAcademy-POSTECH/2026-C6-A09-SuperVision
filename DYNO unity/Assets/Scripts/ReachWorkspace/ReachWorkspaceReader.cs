using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Independent data consumer. Does not reference ReachSession, native callbacks or climbing.
namespace SuperVision.ReachData
{
    [Serializable] public sealed class Position { public float x,y,z; public Vector3 Vector => new Vector3(x,y,z); }
    [Serializable] public sealed class Frame {
        public string id,worldEpochID,origin,units,axes,matrixLayout;
        public float[] canonicalWorldFromMeasurement;
        public bool requiresRegistrationOnLoad;
    }
    [Serializable] public sealed class Parameters {
        public float cellSize,maxLinkDistance,queryTolerance; public double maxTimeGap; public int minimumSupport;
    }
    [Serializable] public sealed class Point { public string observationID,route; public int sequence,segmentID; public Position position; }
    [Serializable] public sealed class Link { public string fromID,toID; public string[] supportIDs; }
    [Serializable] public sealed class Cell { public int x,y,z; public int[] pointIndices; }
    [Serializable] public sealed class Excluded { public string observationID,reason; public Position position; }
    [Serializable] public sealed class Direction {
        public string direction,status; public float maxDistance; public string[] observationIDs;
        public bool HasValue => status == "observed"; // absent optional numbers are zero in JsonUtility; always check status.
    }
    [Serializable] public sealed class Workspace {
        public string algorithm,hand,frameID,status,caution; public int algorithmVersion; public bool fullVolumeReconstructed,hasBounds;
        public Parameters parameters; public Point[] points; public Link[] links; public Cell[] cells; public Excluded[] excluded;
        public Direction[] directions; public float minimumHeight,maximumHeight,minimumDepth,maximumDepth;
    }
    [Serializable] public sealed class Completion { public string route,endReason; public int sampleCount; public float observedDistance; }
    [Serializable] public sealed class Arm { public string hand,workflowStatus; public Completion[] completionReasons; public Workspace workspace; public AssumedRegion assumedRegion; }
    [Serializable] public sealed class ReachRange {
        public string hand, frameID, units, source;
        public Position[] positions;
    }
    [Serializable] public sealed class Result {
        public ReachRange reachRange;
        public int schemaVersion; public string measurementProtocol,sessionID,attemptID,affectedSide,createdAt,generatedAt,workflowStatus,rawRecordRef;
        public bool isSynthetic; public Frame frame; public Arm[] arms;
        public Arm GetArm(string hand) => Array.Find(arms,a=>a.hand==hand);
        public Arm AffectedArm => GetArm(affectedSide);
        public KinematicEstimate modeledReach;
    }
    [Serializable] public sealed class TrackingFlag { public string name; public bool known,value; }
    // Additive affected-tracking provenance. Missing metadata retains legacy midpoint meaning.
    [Serializable] public sealed class ObservationTracking {
        public string positionSource;
        public bool positionEstimated,providerRunning,handTracked,skeletonAvailable;
        public int trackedKnuckleCount;
    }
    [Serializable] public sealed class Observation {
        public string id,hand,route,phase,frameID,jointMethod,inclusion,reason;
        public int sequence,segmentID; public double time,sourceTime; public bool sourceTimeKnown;
        public Position position; public TrackingFlag[] trackingFlags; public BoundaryContext boundaryContext;
        public ObservationTracking tracking;
    }
    [Serializable] public sealed class Event { public double time; public string kind; }
    [Serializable] public sealed class Sample { public string id,route,positionReference; public double time; public Position position,target,headPosition; public bool environmentConflict; }
    [Serializable] public sealed class Report { public int schemaVersion; public string hand; public bool completed,isDemo; public Sample[] samples; public Event[] events; public Completion[] routes; }
    [Serializable] public sealed class RawArm { public string hand,workflowStatus; public Observation[] observations; public Event[] events; public Report report; }
    [Serializable] public sealed class RawRecord {
        public int schemaVersion; public string measurementProtocol,sessionID,attemptID,affectedSide,createdAt,updatedAt,workflowStatus;
        public bool isSynthetic; public Frame frame; public RawArm[] arms; public ForwardReach forwardReach; public KinematicParameters kinematicParameters;
    }
    [Serializable] public sealed class RecognitionTracking {
        public bool providerRunning,handTracked,skeletonAvailable,wristTracked,middleFingerKnuckleTracked,positionEstimated;
        public string positionSource;
        public int trackedKnuckleCount;
    }
    [Serializable] public sealed class RecognizedHand { public string hand; public Position position; public double sourceTime; public RecognitionTracking tracking; }
    [Serializable] public sealed class ForwardReach {
        public string id,hand,capturedAt,interpretation; public Position position; public float forwardDistance,headToHandDistance;
        public string recognitionProtocol; public double affectedRecognitionTime;
        public Frame frame; public double monotonicTime,maximumSourceAge; public RecognizedHand[] recognitionHands; public bool maximumExtensionVerified;
    }
    [Serializable] public sealed class KinematicParameters {
        public string sourceRevision,shoulderMethod,clipping; public float[] lower,upper,calibrationAngles; public int[] intervals;
    }
    [Serializable] public sealed class KinematicPoint { public Position position; public float[] jointAngles; }
    [Serializable] public sealed class KinematicEstimate {
        public string modelID,evidence,measurementID,hand,frameID; public int modelVersion; public bool clinicallyValidated,fullDirectionalCoverage;
        public Position calibrationPosition,shoulderCenter; public float upperArmLength,forearmHandProxyLength,calibrationScale;
        public KinematicParameters parameters; public string[] assumptions; public KinematicPoint[] points;
    }
    public sealed class Evidence { public string State; public float? Distance; public string[] ObservationIDs; }
    public static class ReachWorkspaceReader
    {
        static void Require(bool condition,string message) { if (!condition) throw new InvalidDataException(message); }
        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static bool Valid(Position p) => p!=null && Finite(p.x) && Finite(p.y) && Finite(p.z);
        static bool Hand(string h) => h=="left" || h=="right";
        static bool Status(string s) => s=="notStarted"||s=="inProgress"||s=="completed"||s=="interrupted"||s=="failed"||s=="recalibrated";
        static void Header(int version,string protocol,string session,string attempt,string status)
        {
            Require((version==1&&protocol==null)||(version==2&&protocol=="affected-three-plane-v1")||(version==3&&protocol=="unaffected-forward-kinematics-v1")||
                (version==4&&protocol=="bilateral-continuous-v1"),"Unsupported schema / measurement protocol");
            Require(Guid.TryParse(session,out _) && Guid.TryParse(attempt,out _) && Status(status),"Invalid session metadata");
        }
        static string ReadAffectedSide(ReachJsonPresence json, int version, string side)
        {
            var field = json.Field("affectedSide");
            if (version == 4 && field?.Kind == '0') return null;
            Require(field?.Kind == 's' && Hand(side), "Invalid affectedSide");
            return side;
        }
        static bool Required(int version,string affected,string hand) => version==1 || version==4 || (version==3 ? affected!=hand : affected==hand);
        static bool Completed(int version, Completion[] routes)
        {
            if (version == 4)
                return routes != null && routes.Length == 1 && routes[0]?.route == "continuousSweep";
            return routes != null && routes.Length == 3 && routes[0]?.route == "horizontalSweep" &&
                routes[1]?.route == "frontalArc" && routes[2]?.route == "sagittalArc";
        }
        static void Field(ReachJsonPresence node,string name,char kind) { Require(node.Field(name)!=null&&node.Field(name).Kind==kind,"Missing/invalid kinematic field: "+name); }
        static void ValidateKinematicParameters(KinematicParameters p) {
            float[] lo={-2.9671f,-.5236f,-3.0892f,.08726646f}, hi={3.0543f,1.4661f,3.1241f,2.44346095f};
            Require(p!=null&&p.sourceRevision=="DAS3/d6f2ff0d49ada37bd6c3c1edbacc101ea8d9af92"&&p.lower!=null&&p.upper!=null&&p.calibrationAngles!=null&&p.intervals!=null&&p.lower.Length==4&&p.upper.Length==4&&p.calibrationAngles.Length==4&&p.intervals.Length==4,"Invalid kinematic parameters");
            long count=1;
            for(int i=0;i<4;i++) {
                Require(Finite(p.lower[i])&&Finite(p.upper[i])&&p.lower[i]>=lo[i]&&p.upper[i]<=hi[i]&&p.lower[i]<p.upper[i]&&Finite(p.calibrationAngles[i])&&p.calibrationAngles[i]>=p.lower[i]&&p.calibrationAngles[i]<=p.upper[i]&&p.intervals[i]>=1&&p.intervals[i]<=24,"Invalid kinematic joint limits");
                count*=p.intervals[i]+1;
            }
            Require(count<=100000&&!string.IsNullOrEmpty(p.shoulderMethod)&&!string.IsNullOrEmpty(p.clipping),"Invalid sampling / assumptions");
        }
        static void ValidateTrackedPalm(ReachJsonPresence tracking,int count,bool estimated,bool observed)
        {
            var jointCount=tracking.Field("trackedKnuckleCount");
            if(observed || (jointCount!=null && jointCount.Kind!='0')) Field(tracking,"trackedKnuckleCount",'n');
            Field(tracking,"positionEstimated",'b');
            Require(!estimated && count>=0 && count<=3,"Invalid tracked palm provenance");
            if(observed) Require(count>=1,"A measured palm requires a tracked knuckle");
        }
        static void ValidateForwardReach(ForwardReach m,ReachJsonPresence fields,Frame frame,string affected) {
            Require(m!=null&&Guid.TryParse(m.id,out _)&&Hand(m.hand)&&m.hand!=affected&&Valid(m.position)&&m.position.z<0&&!m.maximumExtensionVerified,"Invalid forward reach");
            fields.Object("position").Position();Field(fields,"maximumExtensionVerified",'b');
            foreach(var name in new[]{"forwardDistance","headToHandDistance","monotonicTime","maximumSourceAge"}) Field(fields,name,'n');
            Require(Finite(m.forwardDistance)&&m.forwardDistance>0&&Mathf.Abs(m.forwardDistance+m.position.z)<.00001f&&Finite(m.headToHandDistance)&&Mathf.Abs(m.headToHandDistance-m.position.Vector.magnitude)<.00001f&&Finite(m.monotonicTime)&&Finite(m.maximumSourceAge)&&m.maximumSourceAge>0&&m.maximumSourceAge<=1,"Invalid measured distances / timestamp");
            ValidateFrame(m.frame);
            Require(frame!=null&&m.frame!=null&&m.frame.id==frame.id&&m.frame.worldEpochID==frame.worldEpochID&&m.frame.origin=="initialHead"&&m.frame.units==frame.units&&m.frame.axes==frame.axes&&m.frame.matrixLayout==frame.matrixLayout&&m.frame.requiresRegistrationOnLoad==frame.requiresRegistrationOnLoad,"Recognition frame mismatch");
            for(int i=0;i<16;i++) Require(Mathf.Abs(frame.canonicalWorldFromMeasurement[i]-m.frame.canonicalWorldFromMeasurement[i])<.00001f,"Recognition matrix mismatch");
            bool sequential=m.recognitionProtocol=="sequential-affected-first-v1";
            Require(m.recognitionProtocol==null||sequential,"Unknown recognition protocol");
            if(sequential) {
                Field(fields,"affectedRecognitionTime",'n');
                Require(Finite(m.affectedRecognitionTime)&&m.affectedRecognitionTime<m.monotonicTime,"Invalid sequential timing");
            } else Require(fields.Field("affectedRecognitionTime")==null,"Unexpected legacy recognition time");
            var hands=fields.Array("recognitionHands");
            Require(m.recognitionHands!=null&&m.recognitionHands.Length==2&&hands.Count==2&&m.recognitionHands[0].hand=="left"&&m.recognitionHands[1].hand=="right","Both recognition sources required");
            for(int i=0;i<2;i++) {
                var h=m.recognitionHands[i];var node=hands[i];node.Object("position").Position();Field(node,"sourceTime",'n');
                var tracking=node.Object("tracking");
                foreach(string key in new[]{"providerRunning","handTracked","skeletonAvailable"}) Field(tracking,key,'b');
                Require(Valid(h.position)&&h.position.z<0&&Finite(h.sourceTime)&&(sequential&&h.hand!=m.hand?m.affectedRecognitionTime:m.monotonicTime)>=h.sourceTime&&(sequential&&h.hand!=m.hand?m.affectedRecognitionTime:m.monotonicTime)-h.sourceTime<=m.maximumSourceAge&&h.tracking!=null&&h.tracking.providerRunning&&h.tracking.handTracked&&h.tracking.skeletonAvailable,"Invalid/stale recognition source");
                if(h.tracking.positionSource=="trackedPalmCenter") {
                    Field(tracking,"positionSource",'s');
                    ValidateTrackedPalm(tracking,h.tracking.trackedKnuckleCount,h.tracking.positionEstimated,true);
                } else if(h.tracking.positionSource=="wrist" && tracking.Field("trackedKnuckleCount")!=null && h.tracking.trackedKnuckleCount==0) {
                    Field(tracking,"wristTracked",'b');
                    Field(tracking,"trackedKnuckleCount",'n');
                    Field(tracking,"positionEstimated",'b');
                    Require(h.tracking.wristTracked && !h.tracking.positionEstimated,"Recognition requires a tracked wrist");
                } else {
                    Field(tracking,"wristTracked",'b');
                    Field(tracking,"middleFingerKnuckleTracked",'b');
                    Require(h.tracking.wristTracked&&h.tracking.middleFingerKnuckleTracked&&!h.tracking.positionEstimated,"Legacy recognition requires both tracked joints");
                }
                if(h.hand==m.hand) Require(Vector3.Distance(h.position.Vector,m.position.Vector)<.00001f,"Measured hand mismatch");
            }
            Require(sequential||m.recognitionHands[0].position.x<m.recognitionHands[1].position.x,"Parallel forward pose required");
        }
        static void ValidateModeledReach(KinematicEstimate m,ReachJsonPresence fields,Frame frame,string affected) {
            Require(m!=null&&m.modelID=="UnilateralForwardCalibratedFK"&&m.modelVersion==1&&m.evidence=="modelBasedEstimateFromSingleRecognitionPose"&&!m.clinicallyValidated&&!m.fullDirectionalCoverage&&Hand(m.hand)&&m.hand!=affected&&frame!=null&&m.frameID==frame.id&&Guid.TryParse(m.measurementID,out _),"Invalid modeled reach metadata");
            Field(fields,"clinicallyValidated",'b');Field(fields,"fullDirectionalCoverage",'b');
            fields.Object("shoulderCenter").Position();fields.Object("calibrationPosition").Position();
            Require(Valid(m.shoulderCenter)&&Valid(m.calibrationPosition)&&Finite(m.upperArmLength)&&m.upperArmLength>0&&Finite(m.forearmHandProxyLength)&&m.forearmHandProxyLength>0&&Finite(m.calibrationScale)&&m.calibrationScale>0&&m.assumptions!=null&&m.assumptions.Length>0,"Invalid modeled scale / assumptions");
            Require(Vector3.Distance(m.shoulderCenter.Vector,new Vector3(m.calibrationPosition.x,m.calibrationPosition.y,0))<.00001f&&m.calibrationPosition.z<0,"Invalid estimated shoulder prior");
            ValidateKinematicParameters(m.parameters);
            var points=fields.Array("points");Require(m.points!=null&&m.points.Length>0&&m.points.Length<=100001&&points.Count==m.points.Length,"Invalid modeled point cloud");
            Require(Vector3.Distance(m.points[0].position.Vector,m.calibrationPosition.Vector)<.00001f,"Model calibration point mismatch");
            for(int i=0;i<m.points.Length;i++) {
                var p=m.points[i];points[i].Object("position").Position();
                Require(p!=null&&Valid(p.position)&&p.position.z<=m.shoulderCenter.z+.000001f&&p.jointAngles!=null&&p.jointAngles.Length==4,"Invalid modeled sample");
                for(int j=0;j<4;j++) Require(Finite(p.jointAngles[j])&&p.jointAngles[j]>=m.parameters.lower[j]&&p.jointAngles[j]<=m.parameters.upper[j],"Modeled joint limit exceeded");
            }
        }
        public static void ValidateFrame(Frame frame)
        {
            if (frame==null) return; // aborted before reference lock
            Require(!string.IsNullOrEmpty(frame.id)&&!string.IsNullOrEmpty(frame.worldEpochID)&&frame.units=="m"&&frame.matrixLayout=="column-major","Invalid frame metadata");
            var m=frame.canonicalWorldFromMeasurement;
            Require(m!=null&&m.Length==16&&Array.TrueForAll(m,Finite),"Invalid frame matrix");
            var x=new Vector3(m[0],m[1],m[2]); var y=new Vector3(m[4],m[5],m[6]); var z=new Vector3(m[8],m[9],m[10]);
            Require(Mathf.Abs(x.magnitude-1)<.001f&&Mathf.Abs(y.magnitude-1)<.001f&&Mathf.Abs(z.magnitude-1)<.001f&&
                Mathf.Abs(Vector3.Dot(x,y))<.001f&&Mathf.Abs(Vector3.Dot(x,z))<.001f&&Mathf.Abs(Vector3.Dot(y,z))<.001f&&
                Vector3.Dot(Vector3.Cross(x,y),z)>.999f&&Mathf.Abs(m[3])+Mathf.Abs(m[7])+Mathf.Abs(m[11])+Mathf.Abs(m[15]-1)<.0001f,"Non-rigid frame matrix");
        }
        public static Result Read(string json)
        {
            var presence=ReachJsonPresence.Parse(json);
            var r=JsonUtility.FromJson<Result>(json); Require(r!=null,"Empty JSON");
            Header(r.schemaVersion,r.measurementProtocol,r.sessionID,r.attemptID,r.workflowStatus);
            r.affectedSide = ReadAffectedSide(presence, r.schemaVersion, r.affectedSide);
            if(!presence.HasObject("frame")) r.frame=null;ValidateFrame(r.frame);
            if(!presence.HasObject("modeledReach")) r.modeledReach=null;
            if(r.schemaVersion==3) {
                if(r.modeledReach!=null) ValidateModeledReach(r.modeledReach,presence.Object("modeledReach"),r.frame,r.affectedSide);
                Require(r.workflowStatus!="completed"||r.modeledReach!=null,"Completed modeled reach missing");
            } else Require(r.modeledReach==null,"Modeled reach mixed into measured protocol");
            Require(r.arms!=null&&r.arms.Length==2&&r.GetArm("left")!=null&&r.GetArm("right")!=null,"Both arms required");
            var armFields=presence.Array("arms");Require(armFields.Count==r.arms.Length,"Arm JSON mismatch");
            for(int armIndex=0;armIndex<r.arms.Length;armIndex++)
            {
                var arm=r.arms[armIndex];var fields=armFields[armIndex];
                if(!fields.HasObject("assumedRegion")) arm.assumedRegion=null;
                else {
                    var assumedFields=fields.Object("assumedRegion");
                    Require(assumedFields.Field("maximumExtensionVerified")!=null&&assumedFields.Field("maximumExtensionVerified").Kind=='b'&&assumedFields.Field("fullDirectionalCoverage")!=null&&assumedFields.Field("fullDirectionalCoverage").Kind=='b',"Missing assumption verification flags");
                    if(!assumedFields.HasObject("center")) arm.assumedRegion.center=null;else assumedFields.Object("center").Position();
                    if(!assumedFields.HasObject("fitDiagnostics")) arm.assumedRegion.fitDiagnostics=null;
                    foreach(var node in assumedFields.Array("nodes")) node.Object("position").Position();
                    foreach(var sample in assumedFields.Array("boundarySamples")) {sample.Object("position").Position();sample.Object("startPosition").Position();}
                }
                if(!fields.HasObject("workspace")) arm.workspace=null;
                Require(Status(arm.workflowStatus),"Invalid arm status");
                if(!Required(r.schemaVersion,r.affectedSide,arm.hand))
                    Require(arm.workflowStatus=="notStarted"&&arm.completionReasons!=null&&arm.completionReasons.Length==0&&arm.workspace==null&&arm.assumedRegion==null&&!fields.HasObject("boundaryModel"),"Unmeasured arm contains results");
                else if(r.workflowStatus=="completed")
                    Require(arm.workflowStatus=="completed"&&(r.schemaVersion==3||Completed(r.schemaVersion, arm.completionReasons)),"Incomplete required result");
                if(r.schemaVersion==3) Require(arm.workspace==null&&arm.assumedRegion==null&&!fields.HasObject("boundaryModel")&&arm.completionReasons!=null&&arm.completionReasons.Length==0,"Modeled reach cannot contain trajectory geometry");
                AssumedReachRegionReader.Validate(arm.assumedRegion,arm.hand,r.frame!=null?r.frame.id:null);
                var w=arm.workspace; if(w==null) continue;
                Require(w.algorithm=="ObservedTrajectoryGraph"&&w.algorithmVersion==1&&!w.fullVolumeReconstructed&&w.hand==arm.hand&&r.frame!=null&&w.frameID==r.frame.id,"Invalid workspace metadata");
                var p=w.parameters;
                Require(p!=null&&Finite(p.cellSize)&&p.cellSize>0&&Finite(p.maxLinkDistance)&&p.maxLinkDistance>0&&Finite(p.maxTimeGap)&&p.maxTimeGap>0&&p.minimumSupport>=3&&Finite(p.queryTolerance)&&p.queryTolerance>0&&p.queryTolerance<=p.cellSize,"Invalid parameters");
                Require(w.points!=null&&w.links!=null&&w.cells!=null&&w.excluded!=null&&w.directions!=null,"Missing geometry arrays");
                var workspaceFields=fields.Object("workspace");
                foreach(var node in workspaceFields.Array("points")) node.Object("position").Position();
                var excludedFields=workspaceFields.Array("excluded");Require(excludedFields.Count==w.excluded.Length,"Excluded JSON mismatch");
                for(int i=0;i<w.excluded.Length;i++) {
                    if(!excludedFields[i].HasObject("position")) w.excluded[i].position=null;else excludedFields[i].Object("position").Position();
                }
                var ids=new HashSet<string>();
                foreach(var pt in w.points) Require(pt!=null&&!string.IsNullOrEmpty(pt.observationID)&&ids.Add(pt.observationID)&&Valid(pt.position),"Invalid/duplicate point");
                foreach(var link in w.links) Require(link!=null&&ids.Contains(link.fromID)&&ids.Contains(link.toID)&&link.supportIDs!=null&&link.supportIDs.Length>=p.minimumSupport&&Array.TrueForAll(link.supportIDs,ids.Contains),"Invalid link");
                foreach(var cell in w.cells) Require(cell!=null&&cell.pointIndices!=null&&Array.TrueForAll(cell.pointIndices,i=>i>=0&&i<w.points.Length),"Invalid cell index");
                Require(!w.hasBounds||(Finite(w.minimumHeight)&&Finite(w.maximumHeight)&&Finite(w.minimumDepth)&&Finite(w.maximumDepth)&&w.minimumHeight<=w.maximumHeight&&w.minimumDepth<=w.maximumDepth),"Invalid bounds");
            }
            r.reachRange = ReadRange(r, presence);
            return r;
        }

        static ReachRange ReadRange(Result result, ReachJsonPresence json)
        {
            ReachRange expected = null;
            var workspace = result.AffectedArm?.workspace;
            var model = result.modeledReach;
            if (result.schemaVersion == 2 && workspace != null)
                expected = new ReachRange { hand = workspace.hand, frameID = workspace.frameID, units = result.frame.units,
                    source = "observedTrajectory", positions = Array.ConvertAll(workspace.points, point => point.position) };
            else if (result.schemaVersion == 3 && model != null)
                expected = new ReachRange { hand = model.hand, frameID = model.frameID, units = result.frame.units,
                    source = "kinematicEstimate", positions = Array.ConvertAll(model.points, point => point.position) };

            if (!json.HasObject("reachRange")) return expected;
            var saved = result.reachRange;
            Require(expected != null && saved != null && saved.source == expected.source && saved.hand == expected.hand &&
                    saved.frameID == expected.frameID && saved.units == expected.units, "Invalid reachRange metadata");
            var coordinates = json.Object("reachRange").Array("positions");
            Require(saved.positions != null && coordinates.Count == expected.positions.Length &&
                    saved.positions.Length == coordinates.Count, "Invalid reachRange point count");
            for (int i = 0; i < coordinates.Count; i++) {
                coordinates[i].Position();
                Require(Valid(saved.positions[i]) && saved.positions[i].Vector.Equals(expected.positions[i].Vector),
                        "reachRange differs from source point");
            }
            return saved;
        }
        public static Result ReadFile(string path) => Read(File.ReadAllText(path));
        public static RawRecord ReadRaw(string json)
        {
            var presence=ReachJsonPresence.Parse(json);
            var r=JsonUtility.FromJson<RawRecord>(json); Require(r!=null,"Empty raw JSON");
            Header(r.schemaVersion,r.measurementProtocol,r.sessionID,r.attemptID,r.workflowStatus);
            r.affectedSide = ReadAffectedSide(presence, r.schemaVersion, r.affectedSide);
            if(!presence.HasObject("frame")) r.frame=null;ValidateFrame(r.frame);
            if(!presence.HasObject("forwardReach")) r.forwardReach=null;
            if(!presence.HasObject("kinematicParameters")) r.kinematicParameters=null;
            if(r.schemaVersion==3) {
                if(r.forwardReach!=null) ValidateForwardReach(r.forwardReach,presence.Object("forwardReach"),r.frame,r.affectedSide);
                if(r.kinematicParameters!=null) ValidateKinematicParameters(r.kinematicParameters);
                Require(r.workflowStatus!="completed"||(r.forwardReach!=null&&r.kinematicParameters!=null),"Completed recognition missing");
            } else Require(r.forwardReach==null&&r.kinematicParameters==null,"Recognition/model data mixed into measured protocol");
            Require(r.arms!=null&&r.arms.Length==2&&r.arms[0].hand=="left"&&r.arms[1].hand=="right","Raw arm order");
            var armFields=presence.Array("arms");Require(armFields.Count==r.arms.Length,"Raw arm JSON mismatch");
            for(int armIndex=0;armIndex<r.arms.Length;armIndex++)
            {
                var arm=r.arms[armIndex];var fields=armFields[armIndex];
                if(!fields.HasObject("report")) arm.report=null;
                Require(Status(arm.workflowStatus)&&arm.observations!=null,"Invalid raw arm");
                if(arm.report!=null) {
                    Require(arm.report.schemaVersion==16&&arm.report.hand==arm.hand&&arm.report.samples!=null,"Invalid legacy report");
                    var samples=fields.Object("report").Array("samples");Require(samples.Count==arm.report.samples.Length,"Report sample JSON mismatch");
                    for(int i=0;i<samples.Count;i++) {
                        samples[i].Object("position").Position();samples[i].Object("target").Position();
                        if(!samples[i].HasObject("headPosition")) arm.report.samples[i].headPosition=null;else samples[i].Object("headPosition").Position();
                    }
                }
                if(!Required(r.schemaVersion,r.affectedSide,arm.hand))
                    Require(arm.workflowStatus=="notStarted"&&arm.observations.Length==0&&arm.events!=null&&arm.events.Length==0&&arm.report==null,"Unmeasured arm contains data");
                else if(r.workflowStatus=="completed")
                    Require(arm.workflowStatus=="completed"&&(r.schemaVersion==3||(arm.report!=null&&arm.report.completed&&Completed(r.schemaVersion, arm.report.routes))),"Incomplete required raw arm");
                if(r.schemaVersion==3) Require(arm.observations.Length==0&&arm.events!=null&&arm.events.Length==0&&arm.report==null,"Recognition cannot contain a trajectory/report");
                int prior=-1; var ids=new HashSet<string>();
                var observationFields=fields.Array("observations");Require(observationFields.Count==arm.observations.Length,"Observation JSON mismatch");
                for(int observationIndex=0;observationIndex<arm.observations.Length;observationIndex++)
                {
                    var o=arm.observations[observationIndex];var original=observationFields[observationIndex];
                    if(!original.HasObject("position")) o.position=null;else original.Object("position").Position();
                    if(!original.HasObject("boundaryContext")) o.boundaryContext=null;else original.Object("boundaryContext").Object("startPosition").Position();
                    Require(o!=null&&o.hand==arm.hand&&o.sequence>prior&&ids.Add(o.id)&&Finite(o.time)&&o.time>=0&&(!o.sourceTimeKnown||Finite(o.sourceTime))&&o.segmentID>=0&&r.frame!=null&&o.frameID==r.frame.id,"Invalid raw observation");
                    Require((o.inclusion=="observed"&&Valid(o.position))||(o.inclusion=="excluded"&&(o.position==null||Valid(o.position))),"Invalid observation evidence");
                    if(!original.HasObject("tracking")) o.tracking=null;
                    if(o.jointMethod=="trackedPalmCenter") Require(o.tracking!=null && o.tracking.positionSource==o.jointMethod,"Missing tracked palm provenance");
                    if(o.tracking!=null) {
                        var tracking=original.Object("tracking");
                        var source=tracking.Field("positionSource");
                        var estimated=tracking.Field("positionEstimated");
                        if(source!=null&&source.Kind!='0') {
                            Require(source.Kind=='s'&&(o.tracking.positionSource=="wrist"||o.tracking.positionSource=="middleFingerKnuckle"||o.tracking.positionSource=="trackedPalmCenter"||
                                ((r.schemaVersion==2||r.schemaVersion==4)&&o.tracking.positionSource=="wristReferencedPalm")),"Invalid measured position source");
                            if(o.tracking.positionSource=="trackedPalmCenter") {
                                bool observed=o.inclusion=="observed";
                                ValidateTrackedPalm(tracking,o.tracking.trackedKnuckleCount,o.tracking.positionEstimated,observed);
                                if(observed) {
                                    foreach(string key in new[]{"providerRunning","handTracked","skeletonAvailable"}) Field(tracking,key,'b');
                                    Require(o.tracking.providerRunning&&o.tracking.handTracked&&o.tracking.skeletonAvailable,"Invalid palm tracking flags");
                                }
                            }
                            Require(o.jointMethod==o.tracking.positionSource,"Joint method / position source mismatch");
                        }
                        if(estimated!=null&&estimated.Kind!='0') Require(estimated.Kind=='b',"Invalid estimated position flag");
                        Require(!o.tracking.positionEstimated||o.inclusion=="excluded","Estimated positions cannot be observed measurements");
                    }
                    if(o.boundaryContext!=null) Require(Valid(o.boundaryContext.startPosition)&&Finite(o.boundaryContext.returnRadius)&&o.boundaryContext.returnRadius>0,"Invalid boundary context");
                    prior=o.sequence;
                }
            }
            return r;
        }
        // Caller must explicitly confirm frame registration in this exact world epoch.
        // A saved epoch string alone does not perform registration after app restart.
        public static Vector3 ToUnityWorld(Result r,Position p,string registeredWorldEpochID)
        {
            Require(Valid(p),"Invalid point"); ValidateFrame(r.frame);
            Require(r.frame!=null&&r.frame.worldEpochID==registeredWorldEpochID,"Reference registration required");
            var m=r.frame.canonicalWorldFromMeasurement; var v=p.Vector;
            return new Vector3(m[0]*v.x+m[4]*v.y+m[8]*v.z+m[12], m[1]*v.x+m[5]*v.y+m[9]*v.z+m[13], -(m[2]*v.x+m[6]*v.y+m[10]*v.z+m[14]));
        }
        public static Vector3 FromUnityWorld(Result r,Vector3 world,string registeredWorldEpochID)
        {
            Require(Finite(world.x)&&Finite(world.y)&&Finite(world.z),"Invalid Unity world position");ValidateFrame(r.frame);
            Require(r.frame!=null&&r.frame.worldEpochID==registeredWorldEpochID,"Reference registration required");
            var m=r.frame.canonicalWorldFromMeasurement;var delta=new Vector3(world.x,world.y,-world.z)-new Vector3(m[12],m[13],m[14]);
            return new Vector3(Vector3.Dot(delta,new Vector3(m[0],m[1],m[2])),Vector3.Dot(delta,new Vector3(m[4],m[5],m[6])),Vector3.Dot(delta,new Vector3(m[8],m[9],m[10])));
        }
        public static Evidence Query(Workspace w,Vector3 p,string frameID,float? tolerance=null)
        {
            Require(w!=null&&w.frameID==frameID,"Frame mismatch"); float radius=tolerance??w.parameters.queryTolerance;
            Require(Finite(p.x)&&Finite(p.y)&&Finite(p.z)&&Finite(radius)&&radius>=0&&radius<=w.parameters.cellSize,"Invalid query");
            Point nearest=null; float distance=float.PositiveInfinity;
            foreach(var point in w.points) { float d=Vector3.Distance(p,point.position.Vector); if(d<distance) {distance=d;nearest=point;} }
            if(nearest!=null&&distance<=radius) return new Evidence {State="observed",Distance=distance,ObservationIDs=new[]{nearest.observationID}};
            var map=new Dictionary<string,Vector3>(); foreach(var point in w.points) map.Add(point.observationID,point.position.Vector);
            foreach(var link in w.links) {
                var a=map[link.fromID]; var ab=map[link.toID]-a; if(ab.sqrMagnitude==0) continue;
                float t=Mathf.Clamp01(Vector3.Dot(p-a,ab)/ab.sqrMagnitude), d=Vector3.Distance(p,a+t*ab);
                if(d<=radius) return new Evidence {State="interpolated",Distance=d,ObservationIDs=link.supportIDs};
            }
            foreach(var e in w.excluded) if(e.position!=null&&Vector3.Distance(p,e.position.Vector)<=radius) return new Evidence {State="excluded",ObservationIDs=new[]{e.observationID}};
            return new Evidence {State="unknown",ObservationIDs=Array.Empty<string>()};
        }
    }
}
