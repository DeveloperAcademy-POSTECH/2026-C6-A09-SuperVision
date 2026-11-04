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
  if(Mathf.Abs(Mathf.DeltaAngle(0,r.eulerAngles.y)-22.5f)>.01f)throw new Exception("Fixed half angle");
  if(Vector3.Angle(r*Vector3.up,Vector3.up)>.01f)throw new Exception("Pitch/roll");
  if(MountainMapSceneView.BillboardRotation(rest,Vector3.zero,Vector3.up)!=rest)throw new Exception("Degenerate view");
  CheckArrow();
  Debug.Log("DIORAMA_CHECKS_PASSED: prefab, route endpoints, fixed 50% angle, upright and degenerate pose");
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
