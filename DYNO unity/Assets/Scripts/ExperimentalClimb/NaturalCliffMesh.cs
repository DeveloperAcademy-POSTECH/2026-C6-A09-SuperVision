#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb
{
    // Sparse, connected rock faces. Layout poses and summit gameplay remain inputs.
    public static class NaturalCliffMesh
    {
        public sealed class Result
        {
            public Mesh Mesh;
            public Vector3[] Left, Right, Rim, BaseRim;
        }
        sealed class Face
        {
            public List<Vector2> Points;
            public Vector3 A,B,C;
            public float Depth(Vector2 p)
            {
                var n=Vector3.Cross(B-A,C-A);
                return A.z-(n.x*(p.x-A.x)+n.y*(p.y-A.y))/n.z;
            }
        }
        sealed class MountPatch
        {
            public Vector2 Center,Half;
            public CliffFacet Facet;
        }
        const float Epsilon=.00001f, PlanarWeld=.00005f;
        static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
        static Vector2 XY(Vector3 p)=>new Vector2(p.x,p.y);
        static Vector3 At(Vector2 p,float z)=>new Vector3(p.x,p.y,z);
        static Vector2 Snap(Vector2 p)=>new Vector2(Mathf.Round(p.x*1000000)/1000000,Mathf.Round(p.y*1000000)/1000000);

        public static Result Build(IClimbLayout layout,CliffStyle style,float summit)
        {
            float bottom=layout.Bounds.min.y-style.bottomMargin, height=summit-bottom;
            float cx=layout.Bounds.center.x;
            float half=(layout.Bounds.size.x+1.34f)*.5f+Mathf.Max(style.sideMargin,style.mountainShoulderWidth);
            float left=cx-half,right=cx+half,back=layout.Bounds.max.z+style.summitDepth;
            // Unequal broken shoulders; straight cut faces, no curved envelope.
            var outline=new List<Vector2> {
                new Vector2(left+.35f,bottom),new Vector2(right-.45f,bottom),
                new Vector2(right,bottom+.65f),new Vector2(right-.18f,summit-height*.18f),
                new Vector2(cx+1.45f,summit-height*.12f),new Vector2(cx+.65f,summit),
                new Vector2(cx-.65f,summit),new Vector2(cx-1.25f,summit-height*.13f),
                new Vector2(left+.12f,summit-height*.34f),new Vector2(left,bottom+.8f)
            };
            outline=Hull(outline);
            // A fixed joint pattern does not consume the hold layout's random sequence.
            var seeds=new[] {new Vector2(-.64f,.12f),new Vector2(.54f,.09f),new Vector2(-.04f,.29f),
                new Vector2(-.77f,.44f),new Vector2(.65f,.46f),new Vector2(-.36f,.64f),
                new Vector2(.15f,.79f),new Vector2(.80f,.88f),new Vector2(-.78f,.91f)};
            for(int i=0;i<seeds.Length;i++)seeds[i]=new Vector2(cx+seeds[i].x*half,bottom+seeds[i].y*height);
            float[] offsets={.05f,.22f,.04f,.32f,.00f,.10f,.26f,.12f,.38f};
            var slopes=new[]{new Vector2(.26f,-.14f),new Vector2(-.30f,.13f),new Vector2(.17f,.20f),
                new Vector2(-.18f,-.25f),new Vector2(.29f,-.16f),new Vector2(-.26f,.12f),
                new Vector2(.21f,-.20f),new Vector2(-.30f,.18f),new Vector2(.19f,.12f)};
            float relief=style.mountainRelief/.35f;
            var faces=new List<Face>();
            for(int cell=0;cell<seeds.Length;cell++) {
                var outer=new List<Vector2>(outline);
                for(int other=0;other<seeds.Length;other++)if(other!=cell) {
                    Vector2 normal=seeds[other]-seeds[cell];
                    outer=Clip(outer,normal,(seeds[other].sqrMagnitude-seeds[cell].sqrMagnitude)*.5f);
                }
                if(outer.Count<3)continue;
                Vector2 center=Center(outer);
                var inner=new List<Vector2>();
                // Broad planes are separated by narrow, deep fractures with visible side faces.
                foreach(var p in outer)inner.Add(Vector2.Lerp(center,p,cell%3==0?.95f:cell%3==1?.97f:.96f));
                Vector2 slope=slopes[cell]*relief;
                float low=0,high=0;foreach(var p in inner){float d=Vector2.Dot(slope,p-center);low=Mathf.Min(low,d);high=Mathf.Max(high,d);}
                if(high-low>.85f){float scale=.85f/(high-low);slope*=scale;low*=scale;high*=scale;}
                float baseDepth=Mathf.Clamp(layout.Bounds.center.z+offsets[cell]*relief,.28f-low,1.2f-high);
                float Plane(Vector2 p)=>baseDepth+Vector2.Dot(slope,p-center);
                float Joint(Vector2 p)=>Mathf.Min(back-.25f,layout.Bounds.center.z+relief*(.82f+.025f*(p.y-bottom)+.025f*(p.x-cx)));
                AddFace(faces,inner,At(center,Plane(center)),At(center+Vector2.right,Plane(center+Vector2.right)),At(center+Vector2.up,Plane(center+Vector2.up)));
                for(int e=0;e<outer.Count;e++) {
                    int next=(e+1)%outer.Count;
                    Vector3 a=At(outer[e],Joint(outer[e])),b=At(outer[next],Joint(outer[next]));
                    Vector3 c=At(inner[next],Plane(inner[next])),d=At(inner[e],Plane(inner[e]));
                    AddTriangleFace(faces,a,b,c);AddTriangleFace(faces,a,c,d);
                }
            }
            var mounts=new List<MountPatch>();
            foreach(var facet in layout.Facets) {
                Vector2 min=XY(layout[facet.First].position),max=min;
                for(int h=facet.First;h<facet.First+facet.Count;h++){var p=XY(layout[h].position);min=Vector2.Min(min,p);max=Vector2.Max(max,p);}
                // Individual personalized mounts are closer than the grouped seeded rows.
                // Keep their planar backing around the same 12 × 9 cm hold footprint.
                var padding=facet.Count==1?new Vector2(.065f,.05f):new Vector2(.095f,.066f);
                mounts.Add(new MountPatch{Center=(min+max)*.5f,Half=(max-min)*.5f+padding,Facet=facet});
            }
            var polygons=new List<List<Vector2>>();
            foreach(var face in faces) {
                var parts=new List<List<Vector2>>{face.Points};
                foreach(var mount in mounts) {
                    parts=SplitRectangle(parts,mount.Center,mount.Half+new Vector2(.14f,.08f));
                    parts=SplitRectangle(parts,mount.Center,mount.Half);
                }
                // Preserve the summit edge and a short planar transition beneath it.
                parts=SplitRectangle(parts,new Vector2(cx,summit),new Vector2(.66f,.19f));
                polygons.AddRange(parts);
            }
            // Share every endpoint and split adjacent edges at T-junctions before triangulation.
            // The back uses only the silhouette, not the front's hold subdivisions.
            var positions=new List<Vector2>();var ids=new Dictionary<Vector2,int>();
            int Register(Vector2 p) {
                p=Snap(p);if(ids.TryGetValue(p,out int id))return id;
                // Match clipping seams before depth projection; depth slopes can amplify a tiny XY crack.
                for(int i=0;i<positions.Count;i++)if((positions[i]-p).sqrMagnitude<PlanarWeld*PlanarWeld){ids[p]=i;return i;}
                id=positions.Count;positions.Add(p);ids.Add(p,id);return id;
            }
            var loops=new List<List<int>>();
            foreach(var poly in polygons) {
                var loop=new List<int>();foreach(var p in poly){int id=Register(p);if(loop.Count==0||loop[loop.Count-1]!=id)loop.Add(id);}
                if(loop.Count>1&&loop[0]==loop[loop.Count-1])loop.RemoveAt(loop.Count-1);
                if(loop.Count>=3)loops.Add(loop);
            }
            float Depth(Vector2 p) {
                float depth=layout.Bounds.center.z,best=float.NegativeInfinity;
                foreach(var f in faces) {
                    float score=float.PositiveInfinity;
                    for(int i=0;i<f.Points.Count;i++) {
                        var a=f.Points[i];var b=f.Points[(i+1)%f.Points.Count];
                        score=Mathf.Min(score,Cross(b-a,p-a)/Mathf.Max(.001f,(b-a).magnitude));
                    }
                    if(score>best){best=score;depth=f.Depth(p);}
                }
                float support=0,sum=0,weights=0;
                foreach(var mount in mounts) {
                    Vector2 d=p-mount.Center;
                    float distance=Mathf.Max(Mathf.Max(0,Mathf.Abs(d.x)-mount.Half.x)/.14f,Mathf.Max(0,Mathf.Abs(d.y)-mount.Half.y)/.08f);
                    float w=Mathf.Clamp01(1-distance);
                    float z=mount.Facet.Depth(p.x,p.y);
                    if(Mathf.Abs(d.x)<=mount.Half.x+.00003f && Mathf.Abs(d.y)<=mount.Half.y+.00003f)return z;
                    support=Mathf.Max(support,w);float influence=w*w/Mathf.Max(.000001f,(1-w)*(1-w));sum+=z*influence;weights+=influence;
                }
                if(weights>0)depth=Mathf.Lerp(depth,sum/weights,support);
                if(Mathf.Abs(p.x-cx)<=.66001f && p.y>summit-.19f) {
                    var last=layout.Facets[layout.Facets.Count-1];
                    depth=Mathf.Lerp(depth,last.Depth(p.x,p.y),Mathf.Clamp01((p.y-(summit-.19f))/.19f));
                }
                return depth;
            }
            var world=new List<Vector3>();foreach(var p in positions)world.Add(At(p,Depth(p)));
            var vertices=new List<Vector3>();
            void Tri(Vector3 a,Vector3 b,Vector3 c){vertices.Add(a);vertices.Add(b);vertices.Add(c);}
            var boundary=new Dictionary<(int,int),int>();
            foreach(var loop in loops) {
                var expanded=new List<int>();
                for(int e=0;e<loop.Count;e++) {
                    int ia=loop[e],ib=loop[(e+1)%loop.Count];var a=positions[ia];var b=positions[ib];
                    var along=new List<(float,int)>{(0,ia)};var delta=b-a;float length=delta.sqrMagnitude;
                    // Each endpoint may shift by PlanarWeld; include the combined displacement at T-junctions.
                    for(int n=0;n<positions.Count;n++) {
                        if(n==ia||n==ib)continue;var d=positions[n]-a;float t=Vector2.Dot(d,delta)/length;
                        if(t>Epsilon && t<1-Epsilon && Mathf.Abs(Cross(delta,d))<2*PlanarWeld*Mathf.Sqrt(length))along.Add((t,n));
                    }
                    along.Sort((a1,b1)=>a1.Item1.CompareTo(b1.Item1));foreach(var pair in along)expanded.Add(pair.Item2);
                }
                Vector2 center=Vector2.zero;foreach(int id in loop)center+=positions[id];center/=loop.Count;
                var middle=At(center,Depth(center));
                // Flat mount fragments need no center fan. Preserve the surrounding rock/summit
                // triangulation and all boundary vertices
                // (including T-junctions) and retain the fan for curved depth blends or collinearity.
                bool flatFragment=false;
                bool insideMount=false;
                foreach(var mount in mounts) {
                    bool contained=true;
                    foreach(int id in expanded) {
                        var delta=positions[id]-mount.Center;
                        if(Mathf.Abs(delta.x)>mount.Half.x+.00003f||Mathf.Abs(delta.y)>mount.Half.y+.00003f){contained=false;break;}
                    }
                    if(contained){insideMount=true;break;}
                }
                if(insideMount&&(expanded.Count==3||expanded.Count==4)) {
                    var a=world[expanded[0]];var b=world[expanded[1]];var c=world[expanded[2]];
                    var normal=Vector3.Cross(b-a,c-a);
                    flatFragment=normal.sqrMagnitude>1e-12f&&Mathf.Abs(Vector3.Dot(middle-a,normal.normalized))<.000001f;
                    if(expanded.Count==4) {
                        var d=world[expanded[3]];
                        flatFragment&=Vector3.Cross(c-a,d-a).sqrMagnitude>1e-12f&&Mathf.Abs(Vector3.Dot(d-a,normal.normalized))<.000001f;
                        if(flatFragment)Tri(a,d,c);
                    }
                    if(flatFragment)Tri(a,c,b);
                }
                for(int e=0;e<expanded.Count;e++) {
                    int a=expanded[e],b=expanded[(e+1)%expanded.Count];
                    if(!flatFragment)Tri(middle,world[b],world[a]);
                    var key=a<b?(a,b):(b,a);boundary.TryGetValue(key,out int count);boundary[key]=count+1;
                }
            }
            var baseRim=new List<Vector3>();
            var rearCenter=new Vector3(cx,(bottom+summit)*.5f,back);
            // Numerical clipping seams can have unmatched subdivisions before the global
            // weld. Only the actual silhouette needs a side wall; interior seams must not
            // grow a spurious wall all the way to the back of the mountain.
            bool OnSilhouette(Vector2 a,Vector2 b) {
                for(int i=0;i<outline.Count;i++) {
                    var start=outline[i];var edge=outline[(i+1)%outline.Count]-start;
                    float length=edge.magnitude;
                    if(Mathf.Abs(Cross(edge,a-start))<=.00005f*length &&
                       Mathf.Abs(Cross(edge,b-start))<=.00005f*length)return true;
                }
                return false;
            }
            // Opposite zero-thickness front folds are cancelled by RemoveSlivers below.
            // An odd incidence (including three before cancellation) still exposes the silhouette.
            foreach(var pair in boundary)if(pair.Value%2==1 && OnSilhouette(positions[pair.Key.Item1],positions[pair.Key.Item2])) {
                int ia=pair.Key.Item1,ib=pair.Key.Item2;Vector3 a=world[ia],b=world[ib];
                // Orient the exterior side from its location around the silhouette.
                var edge=XY(b-a);var midpoint=(XY(a)+XY(b))*.5f;
                if(Cross(edge,new Vector2(cx,(bottom+summit)*.5f)-midpoint)<0){var temp=a;a=b;b=temp;}
                if(a.y<=bottom+.801f && b.y<=bottom+.801f) {
                    if(!baseRim.Contains(a))baseRim.Add(a);if(!baseRim.Contains(b))baseRim.Add(b);
                }
                var ar=new Vector3(a.x,a.y,back);var br=new Vector3(b.x,b.y,back);
                Tri(a,b,br);Tri(a,br,ar);Tri(rearCenter,ar,br);
            }
            vertices=RemoveSlivers(vertices,mounts);
            var mesh=new Mesh{name="Block rock with local hold patches"};
            if(vertices.Count>65535)mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(vertices);var indices=new int[vertices.Count];for(int i=0;i<indices.Length;i++)indices[i]=i;
            mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            var l=new List<Vector3>();var r=new List<Vector3>();
            foreach(var p in outline){if(p.x<cx)l.Add(At(p,Depth(p)));else r.Add(At(p,Depth(p)));}
            l.Sort((a,b)=>a.y.CompareTo(b.y));r.Sort((a,b)=>a.y.CompareTo(b.y));
            baseRim.Sort((a,b)=>a.x.CompareTo(b.x));
            var topLeft=new Vector2(cx-.65f,summit);var topRight=new Vector2(cx+.65f,summit);
            return new Result {Mesh=mesh,BaseRim=baseRim.ToArray(),Left=l.ToArray(),Right=r.ToArray(),
                Rim=new[]{At(topLeft,Depth(topLeft)),At(topRight,Depth(topRight)),At(topRight,back),At(topLeft,back)}};
        }
        // Clipping can create submillimetre intersections. Weld numerical duplicates, then
        // collapse only tiny triangle edges in the entire topology, including the back cap.
        static List<Vector3> RemoveSlivers(List<Vector3> input,List<MountPatch> mounts)
        {
            // Never collapse a mounting-plane vertex into an adjacent relief vertex.
            // Even a submillimetre displacement can tilt the otherwise flat contact backing.
            bool OnMount(Vector3 p) {
                foreach(var mount in mounts) {
                    var d=XY(p)-mount.Center;
                    if(Mathf.Abs(d.x)<=mount.Half.x+.000001f&&Mathf.Abs(d.y)<=mount.Half.y+.000001f&&
                       Mathf.Abs(p.z-mount.Facet.Depth(p.x,p.y))<.000001f)return true;
                }
                return false;
            }
            var points=new List<Vector3>();var protectedPoints=new List<bool>();var triangles=new List<int>();
            // Preserve first-match welding while avoiding a quadratic scan on the device main thread.
            var cells=new Dictionary<(int x,int y,int z),List<int>>();
            (int x,int y,int z) Cell(Vector3 p)=>(Mathf.FloorToInt(p.x/.0001f),Mathf.FloorToInt(p.y/.0001f),Mathf.FloorToInt(p.z/.0001f));
            void Index(int id,Vector3 p) {
                var key=Cell(p);
                if(!cells.TryGetValue(key,out var list)){list=new List<int>();cells.Add(key,list);}
                list.Add(id);
            }
            foreach(var p in input) {
                int id=-1;var cell=Cell(p);
                for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++) {
                    if(!cells.TryGetValue((cell.x+x,cell.y+y,cell.z+z),out var nearby))continue;
                    foreach(int i in nearby)if((id<0||i<id)&&(p-points[i]).sqrMagnitude<1e-8f)id=i;
                }
                bool protect=OnMount(p);
                if(id<0){id=points.Count;points.Add(p);protectedPoints.Add(protect);Index(id,p);}
                else if(protect&&!protectedPoints[id]){
                    cells[Cell(points[id])].Remove(id);
                    points[id]=p;protectedPoints[id]=true;Index(id,p);
                }
                triangles.Add(id);
            }
            var parents=new int[points.Count];for(int i=0;i<parents.Length;i++)parents[i]=i;
            int Root(int i){while(parents[i]!=i){parents[i]=parents[parents[i]];i=parents[i];}return i;}
            bool changed=true;int passes=0;
            while(changed&&passes++<64) {
                changed=false;
                for(int i=0;i<triangles.Count;i+=3) {
                    int a=Root(triangles[i]),b=Root(triangles[i+1]),c=Root(triangles[i+2]);
                    if(a==b||b==c||a==c)continue;
                    if(Vector3.Cross(points[b]-points[a],points[c]-points[a]).sqrMagnitude>1.1e-12f)continue;
                    float ab=(points[a]-points[b]).sqrMagnitude,bc=(points[b]-points[c]).sqrMagnitude,ca=(points[c]-points[a]).sqrMagnitude;
                    int from=b,to=a;if(bc<ab&&bc<ca){from=c;to=b;}else if(ca<ab){from=a;to=c;}
                    if(protectedPoints[from]&&!protectedPoints[to]){int swap=from;from=to;to=swap;}
                    parents[from]=to;changed=true;
                }
            }
            // Welding a narrow clipped polygon can leave a coincident, oppositely wound
            // pair. Cancel that zero-thickness fold instead of retaining four-face edges.
            var faces=new HashSet<(int a,int b,int c)>();
            for(int i=0;i<triangles.Count;i+=3) {
                int a=Root(triangles[i]),b=Root(triangles[i+1]),c=Root(triangles[i+2]);
                if(a==b||b==c||a==c)continue;
                if(b<a&&b<c){int old=a;a=b;b=c;c=old;}
                else if(c<a&&c<b){int old=a;a=c;c=b;b=old;}
                if(!faces.Remove((a,c,b)))faces.Add((a,b,c));
            }
            var result=new List<Vector3>();
            foreach(var face in faces){result.Add(points[face.a]);result.Add(points[face.b]);result.Add(points[face.c]);}
            return result;
        }
        static List<Vector2> Hull(List<Vector2> input)
        {
            input.Sort((a,b)=>a.x==b.x?a.y.CompareTo(b.y):a.x.CompareTo(b.x));
            var hull=new List<Vector2>();
            foreach(var p in input){while(hull.Count>=2&&Cross(hull[hull.Count-1]-hull[hull.Count-2],p-hull[hull.Count-1])<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}
            int lower=hull.Count;
            for(int i=input.Count-2;i>=0;i--){var p=input[i];while(hull.Count>lower&&Cross(hull[hull.Count-1]-hull[hull.Count-2],p-hull[hull.Count-1])<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}
            hull.RemoveAt(hull.Count-1);return hull;
        }
        static Vector2 Center(List<Vector2> p){Vector2 c=Vector2.zero;foreach(var v in p)c+=v;return c/p.Count;}
        static void AddFace(List<Face> faces,List<Vector2> p,Vector3 a,Vector3 b,Vector3 c)
        {if(p.Count>=3)faces.Add(new Face{Points=p,A=a,B=b,C=c});}
        static void AddTriangleFace(List<Face> faces,Vector3 a,Vector3 b,Vector3 c)
        {AddFace(faces,new List<Vector2>{XY(a),XY(b),XY(c)},a,b,c);}
        static List<Vector2> Clip(List<Vector2> poly,Vector2 normal,float offset)
        {
            var result=new List<Vector2>();if(poly.Count==0)return result;
            Vector2 a=poly[poly.Count-1];float da=Vector2.Dot(a,normal)-offset;
            foreach(var b in poly) {
                float db=Vector2.Dot(b,normal)-offset;
                if((da<=0)!=(db<=0))result.Add(Vector2.LerpUnclamped(a,b,da/(da-db)));
                if(db<=0)result.Add(b);a=b;da=db;
            }
            for(int i=result.Count-1;i>=0&&result.Count>1;i--)if((result[i]-result[(i+1)%result.Count]).sqrMagnitude<1e-12f)result.RemoveAt(i);
            return result;
        }
        static List<List<Vector2>> SplitRectangle(List<List<Vector2>> input,Vector2 center,Vector2 half)
        {
            var output=new List<List<Vector2>>();
            var normals=new[]{Vector2.right,Vector2.up,Vector2.left,Vector2.down};
            var offsets=new[]{center.x+half.x,center.y+half.y,-center.x+half.x,-center.y+half.y};
            foreach(var p in input) {
                bool intersects=true;
                for(int side=0;side<4;side++){bool any=false;foreach(var v in p)if(Vector2.Dot(v,normals[side])<offsets[side]){any=true;break;}if(!any){intersects=false;break;}}
                if(!intersects){output.Add(p);continue;}
                var inside=p;
                for(int side=0;side<4&&inside.Count>=3;side++) {
                    var outside=Clip(inside,-normals[side],-offsets[side]);
                    if(outside.Count>=3)output.Add(outside);
                    inside=Clip(inside,normals[side],offsets[side]);
                }
                if(inside.Count>=3)output.Add(inside);
            }
            return output;
        }
    }
}
#endif
