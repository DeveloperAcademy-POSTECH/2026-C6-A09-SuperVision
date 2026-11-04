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
    [Serializable] public sealed class Result {
        public int schemaVersion; public string measurementProtocol,sessionID,attemptID,affectedSide,createdAt,generatedAt,workflowStatus,rawRecordRef;
        public bool isSynthetic; public Frame frame; public Arm[] arms;
        public Arm GetArm(string hand) => Array.Find(arms,a=>a.hand==hand);
        public Arm AffectedArm => GetArm(affectedSide);
    }
    [Serializable] public sealed class TrackingFlag { public string name; public bool known,value; }
    [Serializable] public sealed class Observation {
        public string id,hand,route,phase,frameID,jointMethod,inclusion,reason;
        public int sequence,segmentID; public double time,sourceTime; public bool sourceTimeKnown;
        public Position position; public TrackingFlag[] trackingFlags; public BoundaryContext boundaryContext;
    }
    [Serializable] public sealed class Event { public double time; public string kind; }
    [Serializable] public sealed class Sample { public string id,route,positionReference; public double time; public Position position,target,headPosition; public bool environmentConflict; }
    [Serializable] public sealed class Report { public int schemaVersion; public string hand; public bool completed,isDemo; public Sample[] samples; public Event[] events; public Completion[] routes; }
    [Serializable] public sealed class RawArm { public string hand,workflowStatus; public Observation[] observations; public Event[] events; public Report report; }
    [Serializable] public sealed class RawRecord {
        public int schemaVersion; public string measurementProtocol,sessionID,attemptID,affectedSide,createdAt,updatedAt,workflowStatus;
        public bool isSynthetic; public Frame frame; public RawArm[] arms;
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
        static void Header(int version,string protocol,string session,string attempt,string affected,string status)
        {
            Require((version==1&&protocol==null)||(version==2&&protocol=="affected-three-plane-v1"),"Unsupported schema / measurement protocol");
            Require(Guid.TryParse(session,out _) && Guid.TryParse(attempt,out _) && Hand(affected) && Status(status),"Invalid session metadata");
        }
        static bool Required(int version,string affected,string hand) => version==1 || affected==hand;
        static bool Completed(Completion[] routes) => routes!=null&&routes.Length==3&&routes[0]!=null&&routes[0].route=="horizontalSweep"&&routes[1]!=null&&routes[1].route=="frontalArc"&&routes[2]!=null&&routes[2].route=="sagittalArc";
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
            Header(r.schemaVersion,r.measurementProtocol,r.sessionID,r.attemptID,r.affectedSide,r.workflowStatus);
            if(!presence.HasObject("frame")) r.frame=null;ValidateFrame(r.frame);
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
                    Require(arm.workflowStatus=="completed"&&Completed(arm.completionReasons),"Incomplete required result");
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
            return r;
        }
        public static Result ReadFile(string path) => Read(File.ReadAllText(path));
        public static RawRecord ReadRaw(string json)
        {
            var presence=ReachJsonPresence.Parse(json);
            var r=JsonUtility.FromJson<RawRecord>(json); Require(r!=null,"Empty raw JSON");
            Header(r.schemaVersion,r.measurementProtocol,r.sessionID,r.attemptID,r.affectedSide,r.workflowStatus);
            if(!presence.HasObject("frame")) r.frame=null;ValidateFrame(r.frame);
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
                    Require(arm.workflowStatus=="completed"&&arm.report!=null&&arm.report.completed&&Completed(arm.report.routes),"Incomplete required raw arm");
                int prior=-1; var ids=new HashSet<string>();
                var observationFields=fields.Array("observations");Require(observationFields.Count==arm.observations.Length,"Observation JSON mismatch");
                for(int observationIndex=0;observationIndex<arm.observations.Length;observationIndex++)
                {
                    var o=arm.observations[observationIndex];var original=observationFields[observationIndex];
                    if(!original.HasObject("position")) o.position=null;else original.Object("position").Position();
                    if(!original.HasObject("boundaryContext")) o.boundaryContext=null;else original.Object("boundaryContext").Object("startPosition").Position();
                    Require(o!=null&&o.hand==arm.hand&&o.sequence>prior&&ids.Add(o.id)&&Finite(o.time)&&o.time>=0&&(!o.sourceTimeKnown||Finite(o.sourceTime))&&o.segmentID>=0&&r.frame!=null&&o.frameID==r.frame.id,"Invalid raw observation");
                    Require((o.inclusion=="observed"&&Valid(o.position))||(o.inclusion=="excluded"&&(o.position==null||Valid(o.position))),"Invalid observation evidence");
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
