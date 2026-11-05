using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEngine;

// Geometry-only verification. No simulated grip success is presented as a real hand test.
public static class HoldDrivenRockChecks
{
    [Serializable] public sealed class Measurement
    {
        public string fixture;
        public int seed, holds, triangles, regions, localMountExceptions, groupedHolds, singletonRegions;
        public float maximumPlaneDeviation,minimumNormalDot;
        public double milliseconds;
        public float minimumBroadArea;
    }
    [Serializable] public sealed class Report {public Measurement[] fixtures;public int assertions;}
    [Serializable] public sealed class RegionEvidence
    {public int[] holds;public Vector2 center,slope;public float depth,maximumDeviation,minimumNormalDot,connectedPlaneArea;public int localMountExceptions;}
    [Serializable] public sealed class Snapshot {public Vector3[] vertices,holds;public RegionEvidence[] regions;}
    static int assertions;
    static void Check(bool condition,string reason)
    {assertions++;if(!condition)throw new InvalidOperationException(reason);}

    public static Measurement Verify(IClimbLayout layout,string fixture,RockMountFootprint[] footprints=null,float minimumSummit=0,Vector3[] frontContacts=null)
    {
        footprints=footprints??HoldDrivenRockRegions.DefaultFootprints(layout);
        var original=Enumerable.Range(0,layout.Count).Select(i=>layout[i]).ToArray();
        var style=new CliffStyle();float summit=Mathf.Max(layout.Bounds.max.y+style.summitRise,minimumSummit);
        var timer=Stopwatch.StartNew();
        var result=NaturalCliffMesh.Build(layout,style,summit,footprints);timer.Stop();
        try {
            var mesh=result.Mesh;var vertices=mesh.vertices;
            string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.local-work/terrain-107"));Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,fixture+".json"),JsonUtility.ToJson(new Snapshot{vertices=vertices,holds=original.Select(p=>p.position).ToArray(),regions=result.Regions.Select(r=>new RegionEvidence{
                holds=r.Holds.ToArray(),center=r.Center,slope=r.Slope,depth=r.Depth,maximumDeviation=r.MaximumDeviation,minimumNormalDot=r.MinimumNormalDot,
                connectedPlaneArea=LargestPlaneArea(vertices,r),localMountExceptions=r.LocalMountExceptions}).ToArray()}));
            CheckTopology(vertices);
            Check(mesh.bounds.size.x>4,"Missing wide shoulders");
            Check(Mathf.Abs(mesh.bounds.max.z-(layout.Bounds.max.z+style.summitDepth))<.0001f,"Minimap depth contract changed");
            // Long courses have an explicit linear allowance; do not silently discard mounts.
            Check(vertices.Length/3<=Mathf.Max(6000,layout.Count*150),"Triangle budget exceeded "+fixture+" triangles="+vertices.Length/3);
            for(int h=0;h<layout.Count;h++) {
                Check(layout[h].position==original[h].position&&layout[h].rotation==original[h].rotation,"Hold input mutated");
                var mount=footprints[h];var facet=layout.FacetFor(h);
                foreach(float x in new[]{-.90f,0,.90f})foreach(float y in new[]{-.90f,0,.90f}) {
                    var xy=mount.Center+Vector2.Scale(mount.Half,new Vector2(x,y));
                    CheckSurface(vertices,new Vector3(xy.x,xy.y,facet.Depth(xy.x,xy.y)),-facet.Inward);
                }
                var center=frontContacts==null?new Vector3(mount.Center.x,mount.Center.y,facet.Depth(mount.Center.x,mount.Center.y)-.08f):frontContacts[h];
                foreach(var offset in new[]{new Vector3(0,0,-.40f),new Vector3(0,.20f,-.30f),new Vector3(.15f,.12f,-.30f),new Vector3(-.15f,.12f,-.30f)})
                    Check(!Intersects(vertices,center+offset,center),"Front/upper approach blocked fixture="+fixture+" hold="+h+" offset="+offset.ToString("F3"));
            }
            // The 1.30m rim and the central two-hand edge stay on the final facet.
            var last=layout.Facets[layout.Facets.Count-1];float cx=layout.Bounds.center.x;
            foreach(float x in new[]{-.64f,-.3f,0,.3f,.64f}) {
                CheckSurface(vertices,new Vector3(cx+x,summit-.000001f,last.Depth(cx+x,summit-.000001f)),Vector3.zero,.002f);
            }
            Check(result.BaseRim.Length>=2,"Ground connection lost");
            Check(Mathf.Abs(result.Rim[0].y-summit)<.00001f&&Mathf.Abs(result.Rim[1].x-result.Rim[0].x-1.30f)<.00001f,"Summit rim changed");
            var assigned=result.Regions.SelectMany(r=>r.Holds).ToArray();
            Check(assigned.Length==layout.Count&&assigned.Distinct().Count()==layout.Count,"Every hold belongs to exactly one broad region");
            float minimumArea=float.PositiveInfinity;int exceptions=0;
            foreach(var region in result.Regions) {
                Check(region.Holds.Count>=1&&region.Holds.Count<=4,"Region occupancy");
                Check(region.MaximumDeviation<=HoldDrivenRockRegions.MaximumPlaneDeviation+.00001f,"Cluster plane deviation");
                Check(region.MinimumNormalDot>=HoldDrivenRockRegions.MinimumNormalDot-.00001f,"Cluster normal spread");
                exceptions+=region.LocalMountExceptions;
                if(region.Holds.Count<2)continue;
                float area=LargestPlaneArea(vertices,region);minimumArea=Mathf.Min(minimumArea,area);
                Check(area>.06f,"Grouped holds lack a connected broad plane (area="+area+")");
            }
            if(float.IsPositiveInfinity(minimumArea))minimumArea=0;
            return new Measurement{fixture=fixture,seed=layout.Seed,holds=layout.Count,triangles=vertices.Length/3,
                regions=result.Regions.Count,localMountExceptions=exceptions,groupedHolds=result.Regions.Where(r=>r.Holds.Count>=2).Sum(r=>r.Holds.Count),
                singletonRegions=result.Regions.Count(r=>r.Holds.Count==1),maximumPlaneDeviation=result.Regions.Max(r=>r.MaximumDeviation),minimumNormalDot=result.Regions.Min(r=>r.MinimumNormalDot),milliseconds=timer.Elapsed.TotalMilliseconds,minimumBroadArea=minimumArea};
        } finally {UnityEngine.Object.DestroyImmediate(result.Mesh);}
    }
    public static void CheckTopology(Vector3[] v)
    {
        var edges=new Dictionary<(Vector3,Vector3),(int count,int winding)>();
        void Edge(Vector3 a,Vector3 b) {
            var key=Ordered(a,b);edges.TryGetValue(key,out var value);
            edges[key]=(value.count+1,value.winding+(key.Item1.Equals(a)?1:-1));
        }
        for(int i=0;i<v.Length;i+=3) {
            float area=Vector3.Cross(v[i+1]-v[i],v[i+2]-v[i]).magnitude;
            Check(!float.IsNaN(area)&&!float.IsInfinity(area)&&area>1e-6f,"Degenerate triangle "+i/3);
            Edge(v[i],v[i+1]);Edge(v[i+1],v[i+2]);Edge(v[i+2],v[i]);
        }
        foreach(var edge in edges)Check(edge.Value.count==2&&edge.Value.winding==0,"Open/nonmanifold/inverted edge "+edge.Key+" count="+edge.Value.count+" winding="+edge.Value.winding);
    }
    static (Vector3,Vector3) Ordered(Vector3 a,Vector3 b)
    {
        int cmp=a.x.CompareTo(b.x);if(cmp==0)cmp=a.y.CompareTo(b.y);if(cmp==0)cmp=a.z.CompareTo(b.z);
        return cmp<0?(a,b):(b,a);
    }
    static void CheckSurface(Vector3[] v,Vector3 p,Vector3 normal,float tolerance=.0002f)
    {
        bool hit=false;
        for(int i=0;i<v.Length;i+=3) {
            var a=v[i];var b=v[i+1];var c=v[i+2];
            float det=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y);if(Mathf.Abs(det)<1e-8f)continue;
            float u=((b.y-c.y)*(p.x-c.x)+(c.x-b.x)*(p.y-c.y))/det;
            float w=((c.y-a.y)*(p.x-c.x)+(a.x-c.x)*(p.y-c.y))/det,q=1-u-w;
            if(u<-.0001f||w<-.0001f||q<-.0001f)continue;
            float z=u*a.z+w*b.z+q*c.z;
            Check(z>=p.z-tolerance,"Rock penetrates/occludes protected plane at "+p.ToString("F5"));
            if(Mathf.Abs(z-p.z)<=tolerance&&(normal==Vector3.zero||Vector3.Dot(Vector3.Cross(b-a,c-a).normalized,normal)>.999f))hit=true;
        }
        Check(hit,"Missing mounting plane/normal at "+p.ToString("F5"));
    }
    static bool Intersects(Vector3[] v,Vector3 start,Vector3 end)
    {
        var delta=end-start;
        for(int i=0;i<v.Length;i+=3) {
            var a=v[i];var e1=v[i+1]-a;var e2=v[i+2]-a;var p=Vector3.Cross(delta,e2);float det=Vector3.Dot(e1,p);
            if(Mathf.Abs(det)<1e-9f)continue;
            float inv=1/det;var t=start-a;float u=Vector3.Dot(t,p)*inv;if(u<0||u>1)continue;
            var q=Vector3.Cross(t,e1);float w=Vector3.Dot(delta,q)*inv;if(w<0||u+w>1)continue;
            float distance=Vector3.Dot(e2,q)*inv;if(distance>.00001f&&distance<.99999f)return true;
        }
        return false;
    }
    static float LargestPlaneArea(Vector3[] v,HoldDrivenRockRegions.Region region)
    {
        var eligible=new HashSet<int>();var areas=new Dictionary<int,float>();
        var edges=new Dictionary<(Vector3,Vector3),List<int>>();
        for(int i=0;i<v.Length;i+=3) {
            bool planar=true;
            for(int c=0;c<3;c++){var p=v[i+c];planar&=Mathf.Abs(p.z-region.DepthAt(new Vector2(p.x,p.y)))<.00002f;}
            if(!planar)continue;
            var normal=Vector3.Cross(v[i+1]-v[i],v[i+2]-v[i]);if(normal.z>=0)continue;
            int id=i/3;eligible.Add(id);areas[id]=normal.magnitude*.5f;
            for(int c=0;c<3;c++){var key=Ordered(v[i+c],v[i+(c+1)%3]);if(!edges.TryGetValue(key,out var list)){list=new List<int>();edges.Add(key,list);}list.Add(id);}
        }
        float largest=0;
        while(eligible.Count>0) {
            int first=eligible.First();eligible.Remove(first);var queue=new Queue<int>();queue.Enqueue(first);float area=0;
            while(queue.Count>0) {
                int id=queue.Dequeue();area+=areas[id];
                for(int c=0;c<3;c++)foreach(int next in edges[Ordered(v[id*3+c],v[id*3+(c+1)%3])])if(eligible.Remove(next))queue.Enqueue(next);
            }
            largest=Mathf.Max(largest,area);
        }
        return largest;
    }
    // Asymmetric final mount fixture; no course/planner implementation is changed by this test.
    sealed class Fixture : IClimbLayout
    {
        readonly Pose[] poses;
        public int Seed{get;}public int Count=>poses.Length;public Pose this[int i]=>poses[i];
        public Bounds Bounds{get;}public float GoalHeight=>Bounds.size.y;
        public List<CliffFacet> Facets{get;}=new List<CliffFacet>();public CliffFacet FacetFor(int h)=>Facets[h];
        public Fixture(int count,int seed)
        {
            Seed=seed;poses=new Pose[count];var rng=new System.Random(seed);
            for(int i=0;i<count;i++) {
                var p=new Vector3((i%2==0?-.24f:.28f)+(float)rng.NextDouble()*.45f,-.25f+i*.19f,.25f+(float)rng.NextDouble()*.32f);
                var slope=new Vector2((float)rng.NextDouble()*.3f-.15f,(float)rng.NextDouble()*.3f-.15f);
                var facet=new CliffFacet(i,1,p,slope,p.y-.05f,p.y+.05f);Facets.Add(facet);poses[i]=new Pose(p,facet.Rotation);
            }
            var bounds=new Bounds(poses[0].position,Vector3.zero);foreach(var p in poses)bounds.Encapsulate(p.position);Bounds=bounds;
        }
    }
    [Serializable] public sealed class FixtureFile
    {
        public string schema,status;public int seed;public float goalHeight,minimumSummitHeight;public FixtureHold[] holds;public FixtureSummit summit;
    }
    [Serializable] public sealed class FixtureHold
    {
        public Vector3 contact,mount;public Quaternion rotation,orientation;public Vector3[] corners;public FixtureSize footprint;
    }
    [Serializable] public sealed class FixtureSize {public float width,height,depth;}
    [Serializable] public sealed class FixtureSummit {public float minimumEdgeHeight;}
    sealed class Imported : IClimbLayout
    {
        readonly FixtureFile data;public int Seed=>data.seed;public int Count=>data.holds.Length;
        public Pose this[int i]=>new Pose(data.holds[i].contact,data.schema.EndsWith("/2")?data.holds[i].orientation:data.holds[i].rotation);
        public Bounds Bounds{get;}public float GoalHeight=>data.goalHeight;
        public List<CliffFacet> Facets{get;}=new List<CliffFacet>();public CliffFacet FacetFor(int h)=>Facets[h];
        public readonly RockMountFootprint[] Footprints;
        public Imported(FixtureFile input)
        {
            data=input;Footprints=new RockMountFootprint[Count];var bounds=new Bounds(this[0].position,Vector3.zero);
            for(int i=0;i<Count;i++) {
                var hold=data.holds[i];bounds.Encapsulate(hold.contact);
                // Host fixtures have final contact but conservative model size, not a fitted
                // mounting plane. This depth offset is explicitly provisional in the report.
                bool fitted=data.schema.EndsWith("/2");
                var center=fitted?hold.mount:hold.contact+Vector3.forward*(hold.footprint.depth-.008f);
                var slope=Vector2.zero;
                if(fitted) {
                    var normal=hold.orientation*Vector3.forward;
                    slope=new Vector2(-normal.x/normal.z,-normal.y/normal.z);
                }
                Facets.Add(new CliffFacet(i,1,center,slope,center.y-.06f,center.y+.06f));
                if(fitted) {
                    Check(hold.corners!=null&&hold.corners.Length==8,"Eight fitted corners required");
                    var min=Vector2.positiveInfinity;var max=Vector2.negativeInfinity;
                    for(int c=4;c<8;c++){var p=hold.corners[c];min=Vector2.Min(min,new Vector2(p.x,p.y));max=Vector2.Max(max,new Vector2(p.x,p.y));}
                    Footprints[i]=new RockMountFootprint((min+max)*.5f,(max-min)*.5f+Vector2.one*.005f);
                }else Footprints[i]=new RockMountFootprint(new Vector2(center.x,center.y),new Vector2(hold.footprint.width,hold.footprint.height)*.5f);
            }
            Bounds=bounds;
        }
    }
    public static Measurement VerifyFixture(string file)
    {
        var data=JsonUtility.FromJson<FixtureFile>(File.ReadAllText(file));
        if(data.schema!="dyno-game-terrain-fixture/1"&&data.schema!="dyno-game-terrain-fixture/2")throw new InvalidDataException("Unsupported game fixture");
        var imported=new Imported(data);
        return Verify(imported,"game-"+Path.GetFileNameWithoutExtension(file)+"-"+data.status,imported.Footprints,data.schema.EndsWith("/2")?data.minimumSummitHeight:data.summit.minimumEdgeHeight,data.schema.EndsWith("/2")?data.holds.Select(h=>h.contact).ToArray():null);
    }
    public static void Run()
    {
        try {
            assertions=0;
            var invalidLayout=new Fixture(2,1);var invalid=HoldDrivenRockRegions.DefaultFootprints(invalidLayout);
            invalid[1]=new RockMountFootprint(invalid[0].Center,invalid[0].Half);
            bool overlapRefused=false;try{HoldDrivenRockRegions.Plan(invalidLayout,invalid);}catch(ArgumentException){overlapRefused=true;}
            Check(overlapRefused,"Incompatible overlapping back planes must be explicit, never silently move a hold");
            var rows=new List<Measurement>();
            foreach(int seed in new[]{20261031,1,2,3,4,5,6,7,8,9,10}) {
                rows.Add(Verify(new SeededClimbLayout(seed),"seeded-"+seed));
                rows.Add(Verify(new Fixture(54,seed),"asymmetric-"+seed));
            }
            foreach(int steps in new[]{6,60,200})rows.Add(Verify(new SeededClimbLayout(42,new ClimbLayoutSettings{steps=steps}),"seeded-length-"+steps));
            rows.Add(Verify(new Fixture(106,42),"asymmetric-long"));
            var wide=new Fixture(12,92);var wideMounts=HoldDrivenRockRegions.DefaultFootprints(wide);
            wideMounts[6]=new RockMountFootprint(wideMounts[6].Center,new Vector2(.305f,.05f));
            rows.Add(Verify(wide,"wide-60cm-footprint",wideMounts));
            string fixtureDir=Environment.GetEnvironmentVariable("DYNO_TERRAIN_FIXTURES");
            if(!string.IsNullOrEmpty(fixtureDir))foreach(string file in Directory.GetFiles(fixtureDir,"*.json"))rows.Add(VerifyFixture(file));
            string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.local-work/terrain-107"));
            File.WriteAllText(Path.Combine(dir,"report.json"),JsonUtility.ToJson(new Report{fixtures=rows.ToArray(),assertions=assertions},true));
            UnityEngine.Debug.Log("HOLD_DRIVEN_ROCK_PASSED layouts="+rows.Count+" assertions="+assertions+" maxTriangles="+rows.Max(r=>r.triangles));
            EditorApplication.Exit(0);
        }catch(Exception e){UnityEngine.Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
