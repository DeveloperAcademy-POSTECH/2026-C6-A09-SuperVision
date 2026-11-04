#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEditor;
using SuperVision.MountainMinimap;
public static class DioramaMinimapChecks {
 public static void Verify() {
  var prefab=Resources.Load<GameObject>("DioramaMinimap");
  if(prefab==null)throw new Exception("Prefab missing");
  var route=prefab.GetComponent<DioramaMapAsset>().route;
  if(route.Length<2)throw new Exception("Route missing");
  var g=new MountainMapGeometry{route=route};
  if(g.PointAt(0)!=route[0]||Vector3.Distance(g.PointAt(1),route[route.Length-1])>.0001f)throw new Exception("Endpoints");
  var rest=Quaternion.identity;var target=new Vector3(1,2,1);
  var r=MountainMapSceneView.BillboardRotation(rest,Vector3.zero,target);
  if(Mathf.Abs(Mathf.DeltaAngle(0,r.eulerAngles.y)-22.5f)>.01f)throw new Exception("Fixed 50 percent angle");
  if(Vector3.Angle(r*Vector3.up,Vector3.up)>.01f)throw new Exception("Pitch/roll");
  if(MountainMapSceneView.BillboardRotation(rest,Vector3.zero,Vector3.up)!=rest)throw new Exception("Degenerate view");
  CheckArrow();
  CheckClearance(prefab, g);
  Debug.Log("DIORAMA_CHECKS_PASSED: prefab, route endpoints, fixed 50% angle, upright and degenerate pose");
 }
 static void CheckClearance(GameObject asset, MountainMapGeometry geometry) {
  var baked=asset.GetComponent<DioramaMapAsset>();
  if(baked.surfaceRoute==null || baked.surfaceRoute.Length<100 || baked.markerCenters.Length!=baked.surfaceRoute.Length)throw new Exception("Surface bake missing");
  var root=UnityEngine.Object.Instantiate(asset);
  var arrow=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("MinimapPositionMarker"));
  try {
   var rock=System.Array.Find(root.GetComponentsInChildren<MeshFilter>(),m=>m.name=="Cliff_Main_Rock");
   var collider=rock.gameObject.AddComponent<MeshCollider>();collider.sharedMesh=rock.sharedMesh;Physics.SyncTransforms();
   float front=rock.GetComponent<Renderer>().bounds.max.z+1;
   var verts=new System.Collections.Generic.List<Vector3>();
   foreach(var mf in arrow.GetComponentsInChildren<MeshFilter>())foreach(var v in mf.sharedMesh.vertices)verts.Add(arrow.transform.InverseTransformPoint(mf.transform.TransformPoint(v)));
   if(baked.surfaceRibbon==null)throw new Exception("Surface ribbon missing");
   var ribbon=baked.surfaceRibbon.vertices;var triangle=baked.surfaceRibbon.triangles;
   foreach(var p in ribbon) {
    if(collider.Raycast(new Ray(new Vector3(p.x,p.y,front),Vector3.back),out var surface,10) && p.z-surface.point.z>.007f)throw new Exception("Ribbon vertex detached");
   }
   for(int k=0;k<triangle.Length;k+=3) {
    var p=(ribbon[triangle[k]]+ribbon[triangle[k+1]]+ribbon[triangle[k+2]])/3;
    if(!collider.Raycast(new Ray(new Vector3(p.x,p.y,front),Vector3.back),out var surface,10) || p.z-surface.point.z>.0043f)throw new Exception("Ribbon face bridges a rock fold");
   }
   // Validate the rendered triangles directly; MeshCollider cooking can discard tiny slivers.
   for(int i=0;i<2*(baked.surfaceRoute.Length-1)+1;i++) {
    float sample=i*.5f;int j=Mathf.Min((int)sample,baked.surfaceRoute.Length-2);
    var p=Vector3.Lerp(baked.surfaceRoute[j],baked.surfaceRoute[j+1],sample-j);bool covered=false;
    for(int k=0;k<triangle.Length;k+=3)if(ProjectedContains(p,ribbon[triangle[k]],ribbon[triangle[k+1]],ribbon[triangle[k+2]])){covered=true;break;}
    if(!covered)throw new Exception("Rendered ribbon coverage gap at "+sample);
   }
   var allRock=new System.Collections.Generic.List<MeshCollider>{collider};
   foreach(var mf in root.GetComponentsInChildren<MeshFilter>())if(mf.name.StartsWith("Cliff_") && mf!=rock){var c=mf.gameObject.AddComponent<MeshCollider>();c.sharedMesh=mf.sharedMesh;allRock.Add(c);}
   Physics.SyncTransforms();
   var interior=new System.Collections.Generic.List<Vector3>();
   foreach(var mf in arrow.GetComponentsInChildren<MeshFilter>()) {
    var v=mf.sharedMesh.vertices;var tri=mf.sharedMesh.triangles;
    for(int k=0;k<tri.Length;k+=3)interior.Add(arrow.transform.InverseTransformPoint(mf.transform.TransformPoint((v[tri[k]]+v[tri[k+1]]+v[tri[k+2]])/3)));
   }
   for(int i=0;i<2*(baked.surfaceRoute.Length-1)+1;i++) {
    float sample=i*.5f;int j=Mathf.Min((int)sample,baked.surfaceRoute.Length-2);float t=sample-j;
    var position=Vector3.Lerp(baked.markerCenters[j],baked.markerCenters[j+1],t);var rotation=Quaternion.Slerp(baked.markerRotations[j],baked.markerRotations[j+1],t);
    foreach(var v in interior)foreach(var c in allRock) {
     var p=position+rotation*v;
     if(c.Raycast(new Ray(new Vector3(p.x,p.y,front),Vector3.back),out var surface,10) && p.z-surface.point.z<.005f)throw new Exception("Arrow face buried at "+sample+" in "+c.name);
    }
   }
   float maxOffset=0;
   for(int i=0;i<baked.surfaceRoute.Length;i++) {
    var point=baked.surfaceRoute[i];
    if(!collider.Raycast(new Ray(new Vector3(point.x,point.y,front),Vector3.back),out var hit,10))throw new Exception("Missing rock");
    if(Mathf.Abs(point.z-hit.point.z-.004f)>.0001f)throw new Exception("Route detached from surface");
    maxOffset=Mathf.Max(maxOffset,baked.markerCenters[i].z-point.z);
    if(Vector3.Angle(baked.markerRotations[i]*Vector3.forward,Vector3.forward)>30.1f)throw new Exception("Arrow face tilts too far");
    foreach(var v in verts) {
     var p=baked.markerCenters[i]+baked.markerRotations[i]*v;
     if(collider.Raycast(new Ray(new Vector3(p.x,p.y,front),Vector3.back),out hit,10) && p.z-hit.point.z<.005f)throw new Exception("Arrow intersects surface at "+i);
    }
    if(i>0 && Vector3.Distance(point,baked.surfaceRoute[i-1])>.09f)throw new Exception("Route discontinuity");
   }
   if(maxOffset>.20f)throw new Exception("Arrow detached from route: "+maxOffset);
   Debug.Log("SURFACE_CLEARANCE_PASSED samples="+baked.surfaceRoute.Length+" maxArrowOffset="+maxOffset+" ribbonTriangles="+triangle.Length/3);
  } finally { UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(arrow); }
 }
 static bool ProjectedContains(Vector3 p,Vector3 a,Vector3 b,Vector3 c) {
  if(Math.Abs((double)(b.x-a.x)*(c.y-a.y)-(double)(b.y-a.y)*(c.x-a.x))<1e-12)return false;
  double ab=(double)(b.x-a.x)*(p.y-a.y)-(double)(b.y-a.y)*(p.x-a.x);
  double bc=(double)(c.x-b.x)*(p.y-b.y)-(double)(c.y-b.y)*(p.x-b.x);
  double ca=(double)(a.x-c.x)*(p.y-c.y)-(double)(a.y-c.y)*(p.x-c.x);
  return (ab>=-1e-10 && bc>=-1e-10 && ca>=-1e-10) || (ab<=1e-10 && bc<=1e-10 && ca<=1e-10);
 }
 static void CheckArrow() {
  foreach(var direction in new[]{Vector3.up, new Vector3(1,1,0),new Vector3(-1,1,.4f),Vector3.forward}) {
   var map=new MountainMapGeometry{route=new[]{Vector3.zero,Vector3.zero,direction,direction}};
   foreach(float t in new[]{0f,.5f,1f}) {
    var rotation=MountainMapSceneView.MarkerRotation(map,t,Quaternion.identity);
    if(Vector3.Angle(rotation*Vector3.up,direction)>.05f)throw new Exception("Arrow tip must follow path at "+t);
   }
  }
  var empty=new MountainMapGeometry{route=new[]{Vector3.zero,Vector3.zero}};
  var previous=Quaternion.Euler(0,0,30);
  if(Quaternion.Angle(MountainMapSceneView.MarkerRotation(empty,1,previous),previous)>.01f)throw new Exception("Stationary arrow must retain direction");
  var corner=new MountainMapGeometry{route=new[]{Vector3.zero,Vector3.up,Vector3.up+Vector3.right}};
  var before=MountainMapSceneView.MarkerRotation(corner,.499f,Quaternion.identity);
  var after=MountainMapSceneView.MarkerRotation(corner,.501f,before);
  if(Quaternion.Angle(before,after)>10)throw new Exception("Corner direction jumps");
  var prefab=Resources.Load<GameObject>("MinimapPositionMarker");
  if(prefab==null)throw new Exception("Arrow prefab missing");
  var mesh=prefab.GetComponentInChildren<MeshFilter>();
  if(mesh==null || mesh.sharedMesh==null)throw new Exception("Arrow mesh missing");
  if(prefab.transform.localRotation!=Quaternion.identity || prefab.transform.localScale!=Vector3.one)throw new Exception("Arrow root must be neutral");
  // Parent billboard rotates both the route and arrow; their relative direction stays identical.
  var parent=Quaternion.Euler(0,47,0);
  var local=MountainMapSceneView.MarkerRotation(corner,1,Quaternion.identity);
  if(Vector3.Angle(parent*local*Vector3.up,parent*Vector3.right)>.05f)throw new Exception("Billboard changed arrow heading");
  Debug.Log("ARROW_CHECKS_PASSED diagonal/depth/start/end/duplicates/stationary/corner/prefab/billboard");
 }
 public static void Run(){try{Verify();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
#endif
