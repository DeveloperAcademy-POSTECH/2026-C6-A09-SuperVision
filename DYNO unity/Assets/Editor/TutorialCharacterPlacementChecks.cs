#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class TutorialCharacterPlacementChecks {
 public static void Run() {
  foreach(bool longReach in new[]{false,true}) Verify(longReach);
  Debug.Log("TUTORIAL_CHARACTER244_PASS old unsupported placement reproduced; short/long animated feet supported");
 }
 static void Verify(bool longReach) {
  var route=new FloatingDemoCourse(longReach);float summit=Mathf.Max(3.5f,route.Bounds.max.y+.45f);
  var mesh=route.BuildIslands(summit);var root=new GameObject("Tutorial character placement fixture");
  try {
   var collider=root.AddComponent<MeshCollider>();collider.sharedMesh=mesh;
   var landing=new Vector3(0,summit,FloatingDemoCourse.Depth+.6f);
   var old=landing+new Vector3(-.54f,0,1.88f);
   if(collider.Raycast(new Ray(old+Vector3.up,Vector3.down),out _,2))throw new Exception("Old unsupported placement reproduction changed");
   var character=CheckpointCharacterMarker.Place(root.transform,landing,false);
   if(Vector3.Distance(CheckpointCharacterMarker.OffsetFromLanding,CheckpointCharacterMarker.GetSavedOffset(false))>.00001f)throw new Exception("Saved/default placement mismatch");
   var toward=Vector3.ProjectOnPlane(landing-character.transform.position,Vector3.up).normalized;
   if(Vector3.Dot(character.transform.forward,toward)<.999f)throw new Exception("Character must face the player landing diagonally");
   if(character.transform.position.x<=landing.x || character.transform.position.z<=landing.z+.8f)throw new Exception("Character must remain behind and right of the player");
   var animators=character.GetComponentsInChildren<Animator>();foreach(var a in animators)a.enabled=false;
   float maximumGap=0;int samples=0;
   for(int frame=0;frame<24;frame++) {
    foreach(var a in animators)foreach(var clip in a.runtimeAnimatorController.animationClips)clip.SampleAnimation(a.gameObject,frame/8f);
    var points=new List<Vector3>();float bottom=float.PositiveInfinity;
    foreach(var skin in character.GetComponentsInChildren<SkinnedMeshRenderer>()) {
     var baked=new Mesh();skin.BakeMesh(baked,true);
     foreach(var v in baked.vertices){var p=skin.transform.TransformPoint(v);points.Add(p);bottom=Mathf.Min(bottom,p.y);}
     UnityEngine.Object.DestroyImmediate(baked);
    }
    if(points.Count==0)throw new Exception("No animated character vertices");
    foreach(var p in points)if(p.y<=bottom+.012f) {
     if(!collider.Raycast(new Ray(p+Vector3.up,Vector3.down),out var hit,2))throw new Exception("Animated foot outside rock at "+p);
     float gap=p.y-hit.point.y;maximumGap=Mathf.Max(maximumGap,Mathf.Abs(gap));
     if(gap<-.025f || gap>.025f)throw new Exception("Foot not seated: gap="+gap+" point="+p);
     samples++;
    }
   }
   Debug.Log("TUTORIAL_CHARACTER244_SUPPORT long="+longReach+" root="+character.transform.position+" rear="+mesh.bounds.max.z+" footSamples="+samples+" maxGap="+maximumGap);
  } finally {UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(mesh);}
 }
}
#endif
