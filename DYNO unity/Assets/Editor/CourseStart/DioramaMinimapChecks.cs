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
  foreach(float amount in new[]{0,.25f,.5f,1}) {
   var r=MountainMapSceneView.BillboardRotation(rest,Vector3.zero,target,amount);
   if(Mathf.Abs(Mathf.DeltaAngle(0,r.eulerAngles.y)-45*amount)>.01f)throw new Exception("Billboard amount");
   if(Vector3.Angle(r*Vector3.up,Vector3.up)>.01f)throw new Exception("Pitch/roll");
  }
  if(MountainMapSceneView.BillboardRotation(rest,Vector3.zero,Vector3.up,1)!=rest)throw new Exception("Degenerate view");
  Debug.Log("DIORAMA_CHECKS_PASSED: prefab, route endpoints, 0/25/50/100 angle, upright and degenerate pose");
 }
 public static void Run(){try{Verify();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
#endif
