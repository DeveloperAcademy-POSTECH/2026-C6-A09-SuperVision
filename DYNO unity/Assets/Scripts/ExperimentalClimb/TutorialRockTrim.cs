#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb {
// Clip instead of scaling: retained grip-supporting triangles must not move.
internal static class TutorialRockTrim {
 struct V {public Vector3 p,n;public Vector2 uv;public Color c;
 public static V Mix(V a,V b,float t)=>new V{p=Vector3.Lerp(a.p,b.p,t),n=Vector3.Lerp(a.n,b.n,t).normalized,uv=Vector2.Lerp(a.uv,b.uv,t),c=Color.Lerp(a.c,b.c,t)};}
 public static Mesh Cut(Mesh source,float margin){
 var pos=source.vertices;var normals=source.normals;var uv=source.uv;var colors=source.colors;
 float lo=source.bounds.min.x+margin,hi=source.bounds.max.x-margin;
 var verts=new List<V>();var indices=new List<int>();var left=new List<Vector3>();var right=new List<Vector3>();
 var tris=source.triangles;
 for(int i=0;i<tris.Length;i+=3){
 var poly=new List<V>();for(int j=0;j<3;j++){int k=tris[i+j];poly.Add(new V{p=pos[k],n=normals[k],uv=uv[k],c=colors.Length==pos.Length?colors[k]:Color.white});}
 poly=Clip(poly,lo,true,left);poly=Clip(poly,hi,false,right);
 for(int j=1;j+1<poly.Count;j++)Triangle(poly[0],poly[j],poly[j+1],verts,indices);
 }
 Cap(left,Vector3.left,verts,indices);Cap(right,Vector3.right,verts,indices);
 var mesh=new Mesh{name=source.name+" trimmed "+(margin*2)+"m",indexFormat=IndexFormat.UInt32};var p2=new List<Vector3>();var n2=new List<Vector3>();var u2=new List<Vector2>();var c2=new List<Color>();
 foreach(var v in verts){p2.Add(v.p);n2.Add(v.n);u2.Add(v.uv);c2.Add(v.c);}mesh.SetVertices(p2);mesh.SetNormals(n2);mesh.SetUVs(0,u2);mesh.SetColors(c2);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
 // Shape only the outer shoulders, retaining the central mount/landing surface.
 // Unequal profiles remove the straight clipped silhouette without squeezing grips.
 var shaped=mesh.vertices;var unshaped=mesh.vertices;
 float[] l={.10f,.23f,.06f,.27f,.13f,.31f,.18f};
 float[] r={.25f,.08f,.29f,.12f,.32f,.09f,.26f};
 float Profile(float[] values,float h){float u=Mathf.Clamp01(h)*(values.Length-1);int k=Mathf.Min(values.Length-2,(int)u);return Mathf.Lerp(values[k],values[k+1],u-k);}
 for(int i=0;i<shaped.Length;i++) {
 var v=shaped[i];float h=Mathf.InverseLerp(mesh.bounds.min.y,mesh.bounds.max.y,v.y);
 float side=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,1.05f,Mathf.Abs(v.x)));
 v.x-=Mathf.Sign(v.x)*Profile(v.x<0?l:r,h)*side;
 // Cut the outer top shoulders; leave the flat central summit usable.
 float top=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.80f,1,h));
 v.y-=side*top*(v.x<0?.30f:.48f);
 shaped[i]=v;
 }
 // Align the rock silhouette to the route's X=0 axis (the source mesh was offset).
 float min=float.PositiveInfinity,max=float.NegativeInfinity;
 foreach(var v in shaped){min=Mathf.Min(min,v.x);max=Mathf.Max(max,v.x);}
 float offset=-(min+max)*.5f;
 // Move the outer silhouette while keeping the grip-supporting centre untouched.
 for(int i=0;i<shaped.Length;i++){
 var v=shaped[i];var original=unshaped[i];
 float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,.95f,Mathf.Abs(v.x)));v.x+=offset*edge;
 // A balanced summit footprint blends into the asymmetric lower body.
 // Preserve X±.62m exactly, including the flat landing and long-hold supports.
 float top=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.78f,.96f,Mathf.InverseLerp(mesh.bounds.min.y,mesh.bounds.max.y,original.y)));
 float outer=Mathf.InverseLerp(.62f,original.x<0?-lo:hi,Mathf.Abs(original.x));
 float balancedX=Mathf.Sign(original.x)*(.62f+outer*.30f);
 if(Mathf.Abs(original.x)>.62f) {
 v.x=Mathf.Lerp(v.x,balancedX,top);
 v.y=Mathf.Lerp(v.y,original.y-.24f*Mathf.SmoothStep(0,1,outer),top);
 }
 shaped[i]=v;
 }
 mesh.vertices=shaped;mesh.RecalculateBounds();TrimBack(mesh,1.5f);if(Application.isPlaying)Object.Destroy(source);else Object.DestroyImmediate(source);return mesh;
 }
 // Cut the unseen back in Z without compressing the summit or climbing face.
 static void TrimBack(Mesh mesh,float metres){
 float back=mesh.bounds.max.z-metres;
 var p=mesh.vertices;var n=mesh.normals;var uv=mesh.uv;var c=mesh.colors;var triangles=mesh.triangles;
 var vertices=new List<V>();var ids=new List<int>();var edge=new List<Vector3>();
 for(int i=0;i<triangles.Length;i+=3){
 var poly=new List<V>();for(int j=0;j<3;j++){int k=triangles[i+j];poly.Add(new V{p=new Vector3(p[k].z,p[k].x,p[k].y),n=n[k],uv=uv[k],c=c[k]});}
 poly=Clip(poly,back,false,edge);
 // Convert back before retaining the original triangles.
 for(int j=0;j<poly.Count;j++){var v=poly[j];v.p=new Vector3(v.p.y,v.p.z,v.p.x);poly[j]=v;}
 for(int j=1;j+1<poly.Count;j++)Triangle(poly[0],poly[j],poly[j+1],vertices,ids);
 }
 var caps=new List<V>();var capIds=new List<int>();Cap(edge,Vector3.right,caps,capIds);
 int first=vertices.Count;foreach(var value in caps){var v=value;v.p=new Vector3(v.p.y,v.p.z,v.p.x);v.n=Vector3.forward;vertices.Add(v);}foreach(int k in capIds)ids.Add(first+k);
 var positions=new List<Vector3>();var normals=new List<Vector3>();var uvs=new List<Vector2>();var colors=new List<Color>();
 foreach(var v in vertices){positions.Add(v.p);normals.Add(v.n);uvs.Add(v.uv);colors.Add(v.c);}
 mesh.Clear();mesh.SetVertices(positions);mesh.SetNormals(normals);mesh.SetUVs(0,uvs);mesh.SetColors(colors);mesh.SetTriangles(ids,0);mesh.RecalculateBounds();
 }
 static List<V> Clip(List<V> input,float x,bool above,List<Vector3> edge){
 var output=new List<V>();if(input.Count==0)return output;
 V a=input[input.Count-1];bool ai=above?a.p.x>=x:a.p.x<=x;
 foreach(var b in input){bool bi=above?b.p.x>=x:b.p.x<=x;if(ai!=bi){var v=V.Mix(a,b,(x-a.p.x)/(b.p.x-a.p.x));v.p.x=x;output.Add(v);edge.Add(v.p);}if(bi)output.Add(b);a=b;ai=bi;}return output;
 }
 static void Triangle(V a,V b,V c,List<V> v,List<int> ids){if(Vector3.Cross(b.p-a.p,c.p-a.p).sqrMagnitude<1e-16f)return;int i=v.Count;v.Add(a);v.Add(b);v.Add(c);ids.Add(i);ids.Add(i+1);ids.Add(i+2);}
 static float Cross(Vector3 a,Vector3 b,Vector3 c)=>(b.y-a.y)*(c.z-a.z)-(b.z-a.z)*(c.y-a.y);
 static void Cap(List<Vector3> points,Vector3 normal,List<V> vertices,List<int> ids){
 if(points.Count<3)return;points.Sort((a,b)=>a.y!=b.y?a.y.CompareTo(b.y):a.z.CompareTo(b.z));
 var unique=new List<Vector3>();foreach(var p in points)if(unique.Count==0||(p-unique[unique.Count-1]).sqrMagnitude>1e-12f)unique.Add(p);
 var hull=new List<Vector3>();foreach(var p in unique){while(hull.Count>=2&&Cross(hull[hull.Count-2],hull[hull.Count-1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}int lower=hull.Count;
 for(int i=unique.Count-2;i>=0;i--){var p=unique[i];while(hull.Count>lower&&Cross(hull[hull.Count-2],hull[hull.Count-1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}if(hull.Count>1)hull.RemoveAt(hull.Count-1);
 V Make(Vector3 p)=>new V{p=p,n=normal,uv=new Vector2(p.z,p.y),c=Color.white};
 for(int i=1;i+1<hull.Count;i++){var a=Make(hull[0]);var b=Make(hull[i]);var c=Make(hull[i+1]);if(Vector3.Dot(Vector3.Cross(b.p-a.p,c.p-a.p),normal)<0){var temp=b;b=c;c=temp;}Triangle(a,b,c,vertices,ids);}
 }
}
}
#endif
