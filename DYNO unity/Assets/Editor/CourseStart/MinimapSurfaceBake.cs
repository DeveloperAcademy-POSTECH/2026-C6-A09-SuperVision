#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SuperVision.MountainMinimap;
public static class MinimapSurfaceBake {
 const string Path="Assets/Resources/DioramaMinimap.prefab";
 public static void Bake() {
  var texture=(TextureImporter)AssetImporter.GetAtPath("Assets/Resources/MinimapProgressAtlas.png");
  texture.npotScale=TextureImporterNPOTScale.None;texture.mipmapEnabled=false;texture.alphaIsTransparency=true;
  texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;texture.maxTextureSize=2048;
  texture.textureCompression=TextureImporterCompression.Uncompressed;texture.SaveAndReimport();
  var root=PrefabUtility.LoadPrefabContents(Path);
  GameObject arrow=null;
  try {
   var asset=root.GetComponent<DioramaMapAsset>();
   var source=new MountainMapGeometry { route=asset.route };
   var rock=root.GetComponentsInChildren<MeshFilter>().Single(m=>m.name=="Cliff_Main_Rock");
   var colliders=root.GetComponentsInChildren<MeshFilter>().Where(m=>m.name.StartsWith("Cliff_")).Select(m=>{var c=m.gameObject.AddComponent<MeshCollider>();c.sharedMesh=m.sharedMesh;return c;}).ToArray();
   var collider=colliders.Single(c=>c.name=="Cliff_Main_Rock");
   Physics.SyncTransforms();
   float front=rock.GetComponent<Renderer>().bounds.max.z+1;
   float floor=root.GetComponentsInChildren<Renderer>().Single(r=>r.name=="Ground_Surface").bounds.max.y;
   // Bake in prefab space. No runtime readable mesh or physics collider is needed.
   Func<Vector3,RaycastHit?> hitAt=p=> {
    var world=root.transform.TransformPoint(p);world.z=front;
    if(collider.Raycast(new Ray(world,Vector3.back),out var hit,10))return hit;
    return null;
   };
   const int count=513;
   var points=new Vector3[count];var normals=new Vector3[count];
   for(int i=0;i<count;i++) {
    var raw=source.PointAt(i/(float)(count-1));raw.y=Mathf.Max(raw.y,root.transform.InverseTransformPoint(new Vector3(0,floor,0)).y+.10f);var hit=hitAt(raw);
    if(!hit.HasValue)throw new Exception("Route surface missing at "+i);
    var point=root.transform.InverseTransformPoint(hit.Value.point);
    points[i]=point+Vector3.forward*.004f;
    normals[i]=root.transform.InverseTransformDirection(hit.Value.normal).normalized;
   }
   var ribbon=CreateRibbon(root.transform,rock,points);
   const string meshPath="Assets/Resources/MinimapSurfaceRoute.asset";
   var saved=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
   if(saved==null){AssetDatabase.CreateAsset(ribbon,meshPath);saved=ribbon;}
   else {EditorUtility.CopySerialized(ribbon,saved);UnityEngine.Object.DestroyImmediate(ribbon);}
   asset.surfaceRibbon=saved;
   arrow=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("MinimapPositionMarker"));
   var vertices=ArrowSamples(arrow.transform);
   // Clearance includes the small rocks at the foot, not only the central mountain.
   Func<Vector3,float> frontAt=p=> {
    var world=root.transform.TransformPoint(p);world.z=front;float z=float.NegativeInfinity;
    foreach(var c in colliders)if(c.Raycast(new Ray(world,Vector3.back),out var hit,10))z=Mathf.Max(z,root.transform.InverseTransformPoint(hit.point).z);
    return z;
   };
   var centers=new Vector3[count];var rotations=new Quaternion[count];
   for(int i=0;i<count;i++) {
    var tangent=points[Mathf.Min(count-1,i+3)]-points[Mathf.Max(0,i-3)];
    var normal=Vector3.zero;
    for(int j=Mathf.Max(0,i-8);j<=Mathf.Min(count-1,i+8);j++)normal+=normals[j];
    normal=Vector3.RotateTowards(Vector3.forward,normal.normalized,30*Mathf.Deg2Rad,0).normalized;
    tangent=Vector3.ProjectOnPlane(tangent,normal).normalized;
    if(tangent.sqrMagnitude<.001f)tangent=Vector3.ProjectOnPlane(Vector3.up,normal).normalized;
    var rotation=Quaternion.LookRotation(normal,tangent);
    var center=points[i];float extra=0;
    foreach(var vertex in vertices) {
     var v=center+rotation*vertex;
     extra=Mathf.Max(extra,frontAt(v)+.008f-v.z);
    }
    centers[i]=center+Vector3.forward*extra;rotations[i]=rotation;
   }
   // Verify interpolated poses too; a vertex-only endpoint check misses sharp facet crossings.
   for(int pass=0;pass<3;pass++)for(int i=0;i<count-1;i++) {
    float correction=0;
    foreach(float t in new[]{.25f,.5f,.75f}) {
     var c=Vector3.Lerp(centers[i],centers[i+1],t);var q=Quaternion.Slerp(rotations[i],rotations[i+1],t);
     foreach(var v in vertices){var p=c+q*v;correction=Mathf.Max(correction,frontAt(p)+.008f-p.z);}
    }
    if(correction>0){centers[i]+=Vector3.forward*correction;centers[i+1]+=Vector3.forward*correction;}
   }
   asset.surfaceRoute=points;asset.markerCenters=centers;asset.markerRotations=rotations;
   foreach(var c in colliders)UnityEngine.Object.DestroyImmediate(c);
   PrefabUtility.SaveAsPrefabAsset(root,Path);AssetDatabase.SaveAssets();
   Debug.Log("MINIMAP_SURFACE_BAKED samples="+count+" marker max offset="+centers.Select((p,i)=>p.z-points[i].z).Max());
  } finally { if(arrow!=null)UnityEngine.Object.DestroyImmediate(arrow);PrefabUtility.UnloadPrefabContents(root); }
 }
 public static Vector3[] ArrowSamples(Transform arrow) {
  var result=new System.Collections.Generic.List<Vector3>();
  foreach(var mf in arrow.GetComponentsInChildren<MeshFilter>()) {
   var vertices=mf.sharedMesh.vertices.Select(v=>arrow.InverseTransformPoint(mf.transform.TransformPoint(v))).ToArray();var triangles=mf.sharedMesh.triangles;
   for(int k=0;k<triangles.Length;k+=3) {
    var a=vertices[triangles[k]];var b=vertices[triangles[k+1]];var c=vertices[triangles[k+2]];
    int divisions=Mathf.Max(2,Mathf.CeilToInt(Mathf.Max((b-a).magnitude,Mathf.Max((c-a).magnitude,(c-b).magnitude))/.012f));
    for(int i=0;i<=divisions;i++)for(int j=0;j<=divisions-i;j++)result.Add(a+(b-a)*(i/(float)divisions)+(c-a)*(j/(float)divisions));
   }
  }
  return result.ToArray();
 }
 static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
 static Mesh CreateRibbon(Transform root,MeshFilter rock,Vector3[] points) {
  var verts=new System.Collections.Generic.List<Vector3>();var uv=new System.Collections.Generic.List<Vector2>();var indices=new System.Collections.Generic.List<int>();
  var source=rock.sharedMesh.vertices.Select(v=>root.InverseTransformPoint(rock.transform.TransformPoint(v))).ToArray();var triangles=rock.sharedMesh.triangles;
  var distance=new float[points.Length];
  for(int i=1;i<points.Length;i++)distance[i]=distance[i-1]+Vector3.Distance(points[i-1],points[i]);
  for(int i=0;i<points.Length-1;i++) {
   Vector2 a=points[i],b=points[i+1],delta=b-a;
   if(delta.sqrMagnitude<.00000001f)continue;
   // Each projected region is convex. A miter between very short samples can fold
   // over itself at a corner, so rounded overlapping caps keep the strip continuous.
   var direction=delta.normalized;var normal=new Vector2(-direction.y,direction.x);
   var clip=new Vector2[10];
   for(int j=0;j<=4;j++) {
    float angle=j*Mathf.PI/4;
    clip[j]=b+.010f*(-normal*Mathf.Cos(angle)+direction*Mathf.Sin(angle));
    clip[j+5]=a+.010f*(normal*Mathf.Cos(angle)-direction*Mathf.Sin(angle));
   }
   for(int k=0;k<triangles.Length;k+=3) {
    var p=source[triangles[k]];var q=source[triangles[k+1]];var r=source[triangles[k+2]];
    if(Vector3.Cross(q-p,r-p).z<=.00000001f)continue;
    var polygon=new System.Collections.Generic.List<Vector3>{p,q,r};
    for(int e=0;e<clip.Length && polygon.Count>0;e++) {
     var next=new System.Collections.Generic.List<Vector3>();var c=clip[e];var d=clip[(e+1)%clip.Length]-c;
     var previous=polygon[polygon.Count-1];float previousSide=Cross(d,(Vector2)previous-c);
     foreach(var current in polygon) {
      float side=Cross(d,(Vector2)current-c);
      if((side>=0)!=(previousSide>=0))next.Add(Vector3.Lerp(previous,current,previousSide/(previousSide-side)));
      if(side>=0)next.Add(current);previous=current;previousSide=side;
     }
     polygon=next;
    }
    if(polygon.Count<3)continue;
    // Keep overlapping front-facing facets: a centroid visibility test can discard
    // a partially visible polygon and leave a hole. The rock depth test hides covered facets.
    int first=verts.Count;
    foreach(var v in polygon) {
     float t=Mathf.Clamp01(Vector2.Dot((Vector2)v-a,delta)/delta.sqrMagnitude);
     verts.Add(v+Vector3.forward*.004f);uv.Add(new Vector2((i+t)/(points.Length-1),Mathf.Lerp(distance[i],distance[i+1],t)));
    }
    for(int j=1;j<polygon.Count-1;j++){indices.Add(first);indices.Add(first+j);indices.Add(first+j+1);}
   }
  }
  if(verts.Count<100)throw new Exception("Surface ribbon projection failed: "+verts.Count);
  var mesh=new Mesh{name="Minimap surface ribbon",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(verts);mesh.SetTriangles(indices,0);mesh.SetUVs(0,uv);mesh.RecalculateBounds();
  Debug.Log("SURFACE_RIBBON_BAKED vertices="+verts.Count+" triangles="+indices.Count/3);return mesh;
 }
 public static void Run() { try { Bake();DioramaMinimapChecks.Verify();MinimapHeadFocusChecks.Verify();EditorApplication.Exit(0); } catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);} }
}
#endif
