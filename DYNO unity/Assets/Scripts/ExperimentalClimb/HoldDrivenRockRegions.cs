#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Geometry inputs, never an instruction to move/rotate a hold or change its contact volume.
    public sealed class RockMountFootprint
    {
        public readonly Vector2 Center, Half;
        public RockMountFootprint(Vector2 center,Vector2 half){Center=center;Half=half;}
    }
    public static class HoldDrivenRockRegions
    {
        public sealed class Region
        {
            public readonly List<int> Holds=new List<int>();
            public Vector2 Center, Slope;
            public float Depth, MaximumDeviation, MinimumNormalDot;
            public int LocalMountExceptions;
            public float DepthAt(Vector2 p)=>Depth+Vector2.Dot(Slope,p-Center);
        }
        // Trial geometry values, not product requirements. Complete-cluster limits prevent
        // a succession of small angle changes merging the entire mountain into one face.
        public const int MaximumHolds=4;
        public const float MaximumSpan=1.25f, MaximumPlaneDeviation=.18f, MinimumNormalDot=.80f;
        public static RockMountFootprint[] DefaultFootprints(IClimbLayout layout)
        {
            var mounts=new RockMountFootprint[layout.Count];
            for(int i=0;i<mounts.Length;i++) {
                var p=layout[i].position;
                mounts[i]=new RockMountFootprint(new Vector2(p.x,p.y),new Vector2(.065f,.05f));
            }
            return mounts;
        }
        public static List<Region> Plan(IClimbLayout layout,RockMountFootprint[] mounts)
        {
            if(mounts.Length!=layout.Count)throw new ArgumentException("One fitted footprint required per hold");
            for(int i=0;i<mounts.Length;i++) {
                var m=mounts[i];
                if(m==null||!Finite(m.Center.x)||!Finite(m.Center.y)||!Finite(m.Half.x)||!Finite(m.Half.y)||m.Half.x<=0||m.Half.y<=0)
                    throw new ArgumentException("Invalid fitted footprint at hold "+i);
                for(int j=0;j<i;j++) {
                    var other=mounts[j];var delta=m.Center-other.Center;
                    if(Mathf.Abs(delta.x)>=m.Half.x+other.Half.x||Mathf.Abs(delta.y)>=m.Half.y+other.Half.y)continue;
                    var min=Vector2.Max(m.Center-m.Half,other.Center-other.Half);
                    var max=Vector2.Min(m.Center+m.Half,other.Center+other.Half);
                    foreach(var point in new[]{min,max,new Vector2(min.x,max.y),new Vector2(max.x,min.y)})
                        if(Mathf.Abs(layout.FacetFor(i).Depth(point.x,point.y)-layout.FacetFor(j).Depth(point.x,point.y))>.0002f)
                            throw new ArgumentException("Overlapping projected mounting planes cannot share a front surface: holds "+j+" and "+i);
                }
            }
            var remaining=new List<int>();for(int i=0;i<layout.Count;i++)remaining.Add(i);
            // Spatial ordering rather than input order: recovery/choice holds may be appended.
            remaining.Sort((a,b)=>{int c=mounts[a].Center.y.CompareTo(mounts[b].Center.y);return c!=0?c:a.CompareTo(b);});
            var regions=new List<Region>();
            while(remaining.Count>0) {
                var members=new List<int>{remaining[0]};remaining.RemoveAt(0);
                // Existing shared mounting planes are already an exact 2-4 hold solution.
                var shared=layout.FacetFor(members[0]);
                if(shared.Count>1&&shared.Count<=MaximumHolds) {
                    for(int j=remaining.Count-1;j>=0;j--)if(object.ReferenceEquals(layout.FacetFor(remaining[j]),shared)) {
                        members.Add(remaining[j]);remaining.RemoveAt(j);
                    }
                }
                while(members.Count<MaximumHolds && !(shared.Count>1&&members.Count>1)) {
                    int best=-1;float bestDistance=float.PositiveInfinity;
                    for(int j=0;j<remaining.Count;j++) {
                        int candidate=remaining[j];bool connected=false,valid=true;float distance=0;
                        foreach(int h in members) {
                            float d=Vector2.Distance(mounts[h].Center,mounts[candidate].Center);
                            connected|=d<.80f;valid&=d<=MaximumSpan;distance+=d;
                            valid&=Vector3.Dot(layout.FacetFor(h).Inward,layout.FacetFor(candidate).Inward)>=MinimumNormalDot;
                        }
                        if(!valid||!connected)continue;
                        members.Add(candidate);var trial=Fit(layout,mounts,members);members.RemoveAt(members.Count-1);
                        if(trial.MaximumDeviation>MaximumPlaneDeviation||trial.MinimumNormalDot<MinimumNormalDot)continue;
                        if(distance<bestDistance){bestDistance=distance;best=j;}
                    }
                    if(best<0)break;
                    members.Add(remaining[best]);remaining.RemoveAt(best);
                }
                regions.Add(Fit(layout,mounts,members));
            }
            return regions;
        }
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        static Region Fit(IClimbLayout layout,RockMountFootprint[] mounts,List<int> members)
        {
            var region=new Region{MinimumNormalDot=1};region.Holds.AddRange(members);
            foreach(int h in members){region.Center+=mounts[h].Center;region.Slope+=layout.FacetFor(h).Slope;}
            region.Center/=members.Count;region.Slope/=members.Count;
            float meanDepth=0;
            foreach(int h in members)meanDepth+=layout.FacetFor(h).Depth(mounts[h].Center.x,mounts[h].Center.y);
            meanDepth/=members.Count;
            // Fit the whole cluster, with a normal prior. This avoids parallel stepped cards
            // when fixed personalized contacts have varied depth and identical holder normals.
            float xx=.10f,yy=.10f,xy=0,xz=.10f*region.Slope.x,yz=.10f*region.Slope.y;
            foreach(int h in members) {
                var delta=mounts[h].Center-region.Center;
                float z=layout.FacetFor(h).Depth(mounts[h].Center.x,mounts[h].Center.y)-meanDepth;
                xx+=delta.x*delta.x;yy+=delta.y*delta.y;xy+=delta.x*delta.y;xz+=delta.x*z;yz+=delta.y*z;
            }
            float determinant=xx*yy-xy*xy;
            region.Slope=new Vector2((xz*yy-yz*xy)/determinant,(yz*xx-xz*xy)/determinant);
            if(region.Slope.magnitude>.45f)region.Slope=region.Slope.normalized*.45f;
            region.Depth=meanDepth;
            float backOffset=0,frontOffset=0;
            foreach(int h in members) {
                var f=layout.FacetFor(h);float deviation=0;
                var broadNormal=new Vector3(-region.Slope.x,-region.Slope.y,1).normalized;
                region.MinimumNormalDot=Mathf.Min(region.MinimumNormalDot,Vector3.Dot(broadNormal,f.Inward));
                foreach(int other in members)region.MinimumNormalDot=Mathf.Min(region.MinimumNormalDot,Vector3.Dot(f.Inward,layout.FacetFor(other).Inward));
                for(int corner=0;corner<4;corner++) {
                    var p=mounts[h].Center+Vector2.Scale(mounts[h].Half,new Vector2((corner&1)==0?-1:1,(corner&2)==0?-1:1));
                    float residual=f.Depth(p.x,p.y)-region.DepthAt(p);
                    deviation=Mathf.Max(deviation,Mathf.Abs(residual));backOffset=Mathf.Max(backOffset,residual);frontOffset=Mathf.Min(frontOffset,residual);
                }
                region.MaximumDeviation=Mathf.Max(region.MaximumDeviation,deviation);

            }
            // Plane behind every fixed footprint. Each differing mount is connected locally;
            // it is never reported as lying exactly on the broad plane.
            region.Depth+=backOffset;
            region.MaximumDeviation=backOffset-frontOffset;
            region.LocalMountExceptions=0;
            foreach(int h in members) {
                var f=layout.FacetFor(h);bool exception=(f.Slope-region.Slope).sqrMagnitude>.000004f;
                for(int corner=0;corner<4;corner++) {
                    var p=mounts[h].Center+Vector2.Scale(mounts[h].Half,new Vector2((corner&1)==0?-1:1,(corner&2)==0?-1:1));
                    exception|=Mathf.Abs(f.Depth(p.x,p.y)-region.DepthAt(p))>.002f;
                }
                if(exception)region.LocalMountExceptions++;
            }
            return region;
        }
    }
}
#endif
