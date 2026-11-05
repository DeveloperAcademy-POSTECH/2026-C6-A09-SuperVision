using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ReachData
{
    [Serializable] public sealed class BoundaryContext {
        public string protocolID; public Position startPosition; public bool excursionConfirmed,returnObserved,maximumExtensionVerified; public float returnRadius;
    }
    [Serializable] public sealed class AssumedParameters {
        public float inwardMargin,boundaryTolerance,spatialBinSize,angularBinDegrees,maximumAngularGapDegrees,maxSupportStep;
        public float minimumSpatialSpan,maximumCenterExtrapolationFraction,startExclusionMargin,minimumNodeRadius;
        public double maxTimeGap,centerPivotTolerance; public int minimumBoundarySamples,minimumSamplesPerRoute,maximumNodes;
    }
    [Serializable] public sealed class BoundarySample {
        public string observationID,route,selection; public string[] supportIDs; public int segmentID; public double time; public Position position,startPosition;
    }
    [Serializable] public sealed class RadialNode {
        public Position position; public float radius; public string observationID,route,evidence; public string[] supportIDs;
    }
    [Serializable] public sealed class BoundaryFit { public int supportedDirections,unknownDirections; public float maximumAbsoluteRadialDifference,meanAbsoluteRadialDifference; }
    [Serializable] public sealed class RadialFace { public int[] indices; }
    [Serializable] public sealed class AssumedRegion {
        public string model,hand,frameID,status,centerMethod; public int modelVersion;
        public string[] insufficiencyReasons,assumptions; public Position center; public AssumedParameters parameters;
        public BoundarySample[] boundarySamples; public RadialNode[] nodes; public RadialFace[] triangles;
        public BoundaryFit fitDiagnostics;
        public bool maximumExtensionVerified,fullDirectionalCoverage;
    }
    public sealed class RegionEvidence {
        public string State,Relation; public bool AngularBoundary; public float? RadialLimit,RadiusFromCenter; public string[] ObservationIDs;
    }
    public static class AssumedReachRegionReader {
        static void Require(bool value,string text) { if(!value) throw new InvalidDataException(text); }
        static bool Finite(float x) => !float.IsNaN(x)&&!float.IsInfinity(x);
        static bool Valid(Position p) => p!=null&&Finite(p.x)&&Finite(p.y)&&Finite(p.z);
        public static void Validate(AssumedRegion r,string hand,string frameID) {
            if(r==null) return; // old JSON without the extension
            Require(r.model=="LimitedAngularRadialPatches"&&r.modelVersion==1&&r.hand==hand&&r.frameID==frameID&&!r.maximumExtensionVerified&&!r.fullDirectionalCoverage,"Invalid assumed-region metadata");
            Require(r.status=="insufficient"||r.status=="partialCandidate","Unknown region status");
            Require(r.assumptions!=null&&r.assumptions.Length>=4&&!string.IsNullOrEmpty(r.centerMethod),"Missing model assumptions");
            var p=r.parameters;
            Require(p!=null&&Finite(p.inwardMargin)&&p.inwardMargin>=0&&Finite(p.boundaryTolerance)&&p.boundaryTolerance>0&&p.boundaryTolerance<=.01f&&
                Finite(p.spatialBinSize)&&p.spatialBinSize>=.001f&&Finite(p.angularBinDegrees)&&p.angularBinDegrees>=2&&p.angularBinDegrees<=30&&
                Finite(p.maximumAngularGapDegrees)&&p.maximumAngularGapDegrees>=p.angularBinDegrees&&p.maximumAngularGapDegrees<=90&&
                !double.IsNaN(p.maxTimeGap)&&!double.IsInfinity(p.maxTimeGap)&&p.maxTimeGap>0&&Finite(p.maxSupportStep)&&p.maxSupportStep>0&&
                Finite(p.minimumSpatialSpan)&&p.minimumSpatialSpan>0&&Finite(p.maximumCenterExtrapolationFraction)&&p.maximumCenterExtrapolationFraction>=0&&p.maximumCenterExtrapolationFraction<=1&&
                Finite(p.startExclusionMargin)&&p.startExclusionMargin>=0&&Finite(p.minimumNodeRadius)&&p.minimumNodeRadius>0&&p.minimumBoundarySamples>=12&&p.minimumSamplesPerRoute>=3&&p.maximumNodes>=12&&p.maximumNodes<=256&&
                p.centerPivotTolerance>0&&p.centerPivotTolerance<.1,"Invalid assumed parameters");
            Require(r.boundarySamples!=null&&r.nodes!=null&&r.triangles!=null&&r.nodes.Length<=p.maximumNodes,"Missing assumed arrays");
            var ids=new HashSet<string>();
            foreach(var s in r.boundarySamples) Require(s!=null&&ids.Add(s.observationID)&&Valid(s.position)&&Valid(s.startPosition)&&s.supportIDs!=null&&s.supportIDs.Length>=3,"Invalid boundary sample");
            foreach(var n in r.nodes) Require(n!=null&&Valid(n.position)&&Finite(n.radius)&&n.radius>0&&ids.Contains(n.observationID)&&n.supportIDs!=null&&n.supportIDs.Length>=3,"Invalid radial node");
            foreach(var f in r.triangles) Require(f!=null&&f.indices!=null&&f.indices.Length==3&&f.indices[0]!=f.indices[1]&&f.indices[1]!=f.indices[2]&&f.indices[0]!=f.indices[2]&&Array.TrueForAll(f.indices,i=>i>=0&&i<r.nodes.Length),"Invalid angular triangle");
            Require(r.center==null||Valid(r.center),"Invalid region center");
            if(r.center!=null) foreach(var n in r.nodes) Require(Mathf.Abs(Vector3.Distance(n.position.Vector,r.center.Vector)-n.radius)<.001f,"Inconsistent radial radius");
            if(r.center!=null) {
                var faces=new HashSet<string>();float cosine=Mathf.Cos(p.maximumAngularGapDegrees*Mathf.Deg2Rad);
                Require(r.triangles.Length<=r.nodes.Length*2,"Too many angular faces");
                foreach(var f in r.triangles) {
                    var indices=(int[])f.indices.Clone();Array.Sort(indices);Require(faces.Add(string.Join(",",indices)),"Duplicate angular face");
                    var a=(r.nodes[f.indices[0]].position.Vector-r.center.Vector).normalized;
                    var b=(r.nodes[f.indices[1]].position.Vector-r.center.Vector).normalized;
                    var c=(r.nodes[f.indices[2]].position.Vector-r.center.Vector).normalized;
                    Require(Vector3.Dot(Vector3.Cross(b-a,c-a),a)>.000001f&&Vector3.Dot(a,b)>=cosine-.00001f&&Vector3.Dot(b,c)>=cosine-.00001f&&Vector3.Dot(c,a)>=cosine-.00001f&&Mathf.Abs(Vector3.Dot(a,Vector3.Cross(b,c)))>.00001f,"Unsupported angular face");
                }
            }
            if(r.fitDiagnostics!=null) Require(r.fitDiagnostics.supportedDirections>=0&&r.fitDiagnostics.unknownDirections>=0&&r.fitDiagnostics.supportedDirections+r.fitDiagnostics.unknownDirections==r.boundarySamples.Length&&Finite(r.fitDiagnostics.maximumAbsoluteRadialDifference)&&Finite(r.fitDiagnostics.meanAbsoluteRadialDifference),"Invalid boundary fit diagnostics");
            Require(r.status!="partialCandidate"||(Valid(r.center)&&r.triangles.Length>0),"Candidate without angular support");
        }
        // Reuse topology for a fixed planning input. No global cache and no inferred geometry.
        // Create a new query object if triangle indices change.
        public sealed class PreparedQueries {
            readonly AssumedRegion region;
            readonly Dictionary<ulong,int> edges;
            public PreparedQueries(AssumedRegion value) { region=value;edges=BuildEdges(value); }
            public RegionEvidence RadialLimit(Vector3 direction,bool contracted=true)=>AssumedReachRegionReader.RadialLimit(region,direction,contracted,edges);
            public RegionEvidence Query(Vector3 position,string frameID,bool contracted=true)=>AssumedReachRegionReader.Query(region,position,frameID,contracted,edges);
        }
        static ulong EdgeKey(int a,int b)=>((ulong)(uint)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);
        static Dictionary<ulong,int> BuildEdges(AssumedRegion r) {
            var edges=new Dictionary<ulong,int>();
            if(r?.triangles!=null)foreach(var f in r.triangles)for(int i=0;i<3;i++) {
                ulong key=EdgeKey(f.indices[i],f.indices[(i+1)%3]);
                edges.TryGetValue(key,out int count);edges[key]=count+1;
            }
            return edges;
        }
        public static RegionEvidence RadialLimit(AssumedRegion r,Vector3 direction,bool contracted=true)=>RadialLimit(r,direction,contracted,null);
        static RegionEvidence RadialLimit(AssumedRegion r,Vector3 direction,bool contracted,Dictionary<ulong,int> edges) {
            Require(Finite(direction.x)&&Finite(direction.y)&&Finite(direction.z)&&direction.sqrMagnitude>0,"Invalid direction");
            if(r==null||r.status!="partialCandidate"||r.center==null) return new RegionEvidence {State="unknown",Relation="unknown",ObservationIDs=Array.Empty<string>()};
            var d=direction.normalized; float? best=null; string[] ids=Array.Empty<string>();bool angularBoundary=false;
            if(edges==null)edges=BuildEdges(r);
            foreach(var face in r.triangles) {
                var a=r.nodes[face.indices[0]].position.Vector-r.center.Vector;
                var b=r.nodes[face.indices[1]].position.Vector-r.center.Vector;
                var c=r.nodes[face.indices[2]].position.Vector-r.center.Vector;
                float det=Vector3.Dot(a,Vector3.Cross(b,c)); if(Mathf.Abs(det)<=.00000001f) continue;
                var coeff=new Vector3(Vector3.Dot(d,Vector3.Cross(b,c)),Vector3.Dot(a,Vector3.Cross(d,c)),Vector3.Dot(a,Vector3.Cross(b,d)))/det;
                float sum=coeff.x+coeff.y+coeff.z;
                if(Mathf.Min(coeff.x,Mathf.Min(coeff.y,coeff.z))<-.00001f||sum<=0) continue;
                float radius=1/sum-(contracted?r.parameters.inwardMargin:0); if(radius<=0) continue;
                bool onEdge=false;for(int i=0;i<3;i++) if(Mathf.Abs(coeff[i]/sum)<=.00001f&&edges[EdgeKey(face.indices[(i+1)%3],face.indices[(i+2)%3])]==1) onEdge=true;
                if(!best.HasValue||radius>best.Value) {
                    best=radius;angularBoundary=onEdge;var support=new HashSet<string>();foreach(int i in face.indices) foreach(string id in r.nodes[i].supportIDs) support.Add(id);
                    var sorted=new List<string>(support);sorted.Sort(StringComparer.Ordinal);ids=sorted.ToArray();
                } else if(Mathf.Abs(radius-best.Value)<.000001f&&onEdge) angularBoundary=true;
            }
            return new RegionEvidence {State=best.HasValue?"assumedReachable":"unknown",Relation=best.HasValue?"boundary":"unknown",RadialLimit=best,AngularBoundary=angularBoundary,ObservationIDs=ids};
        }
        public static RegionEvidence Query(AssumedRegion r,Vector3 position,string frameID,bool contracted=true)=>Query(r,position,frameID,contracted,null);
        static RegionEvidence Query(AssumedRegion r,Vector3 position,string frameID,bool contracted,Dictionary<ulong,int> edges) {
            Require(Finite(position.x)&&Finite(position.y)&&Finite(position.z),"Invalid point");
            if(r==null) return new RegionEvidence {State="unknown",Relation="unknown",ObservationIDs=Array.Empty<string>()};
            Require(r.frameID==frameID,"Assumed-region frame mismatch");
            if(r.status!="partialCandidate"||r.center==null) return new RegionEvidence {State="unknown",Relation="unknown",ObservationIDs=Array.Empty<string>()};
            var delta=position-r.center.Vector;float length=delta.magnitude;
            if(length<=.000001f) {
                var used=new HashSet<int>();foreach(var face in r.triangles) foreach(int i in face.indices) used.Add(i);
                var indices=new List<int>(used);indices.Sort();RadialNode node=null;
                foreach(int i in indices) if(r.nodes[i].radius>(contracted?r.parameters.inwardMargin:0)) {node=r.nodes[i];break;}
                return new RegionEvidence {State=node!=null?"assumedReachable":"unknown",Relation=node!=null?"boundary":"unknown",RadiusFromCenter=length,ObservationIDs=node!=null?node.supportIDs:Array.Empty<string>()};
            }
            var result=RadialLimit(r,delta,contracted,edges);result.RadiusFromCenter=length;
            if(!result.RadialLimit.HasValue) return result;
            float limit=result.RadialLimit.Value;
            result.Relation=length>limit+r.parameters.boundaryTolerance?"outside":(Mathf.Abs(length-limit)<=r.parameters.boundaryTolerance||result.AngularBoundary?"boundary":"inside");
            result.State=result.Relation=="outside"?"unknown":"assumedReachable";return result;
        }
        public static RegionEvidence QueryUnityWorld(Result r,string hand,Vector3 position,string registeredWorldEpochID,bool contracted=true) {
            var local=ReachWorkspaceReader.FromUnityWorld(r,position,registeredWorldEpochID);
            return QueryArm(r.GetArm(hand),local,r.frame.id,contracted);
        }
        public static RegionEvidence QueryArm(Arm arm,Vector3 position,string frameID,bool contracted=true) {
            Require(arm!=null,"Missing arm");
            if(arm.workspace!=null) {
                var observed=ReachWorkspaceReader.Query(arm.workspace,position,frameID);
                if(observed.State!="unknown") return new RegionEvidence {State=observed.State,Relation="observation",ObservationIDs=observed.ObservationIDs};
            }
            return Query(arm.assumedRegion,position,frameID,contracted);
        }
    }
}
