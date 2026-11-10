using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Hands;

[InitializeOnLoad]
public static class GloveTrackingSetup
{
 const string Out = "Assets/Models/Hand/TrackedGlove";
 const string Report = "/Users/bibi/Documents/ChatGPT/챌6/glove_v3/unity_validation.txt";
 static GloveTrackingSetup() { EditorApplication.delayCall += Auto; }
 static void Auto() {
  if(SessionState.GetBool("DYNO.GloveSetup.V1",false))return;
  if(EditorApplication.isCompiling || EditorApplication.isUpdating){EditorApplication.delayCall+=Auto;return;}
  SessionState.SetBool("DYNO.GloveSetup.V1",true);
  if(!File.Exists(Report)) Build();
 }
 static Transform Bone(Transform root,string name) => root.GetComponentsInChildren<Transform>(true).Single(t=>t.name==name);
 static Matrix4x4 Frame(Transform root) {
  var wrist=Bone(root,"L_Wrist").position;
  var f=(Bone(root,"L_MiddleProximal").position-wrist).normalized;
  var across=(Bone(root,"L_IndexProximal").position-Bone(root,"L_LittleProximal").position).normalized;
  var normal=Vector3.Cross(f,across).normalized;
  float length=Vector3.Distance(wrist,Bone(root,"L_MiddleProximal").position);
  return Matrix4x4.TRS(wrist,Quaternion.LookRotation(f,normal),Vector3.one*length);
 }
 [MenuItem("Tools/DYNO/Create and Test Tracked Left Glove")]
 public static void Build() {
  GameObject target=null,source=null;
  try {
   if(EditorApplication.isPlaying)throw new Exception("Stop Play Mode first.");
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Hands/1.7.3/HandVisualizer/Prefabs/Left Hand Tracking.prefab");
   var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/LeftGlove_Unity.fbx");
   if(!prefab || !model)throw new Exception("Missing original left hand prefab or glove FBX.");
   if(AssetDatabase.IsValidFolder(Out))throw new Exception("TrackedGlove output exists; preserving it. Delete or rename intentionally before rebuilding.");
   AssetDatabase.CreateFolder("Assets/Models/Hand","TrackedGlove");
   source=UnityEngine.Object.Instantiate(model);target=UnityEngine.Object.Instantiate(prefab);
   source.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
   target.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
   target.name="Left Glove Tracking";
   var events=target.GetComponent<XRHandTrackingEvents>();
   var driver=target.GetComponent<XRHandSkeletonDriver>();
   if(!events || !driver)throw new Exception("Original tracking components missing.");
   foreach(var c in target.GetComponentsInChildren<XRHandMeshController>(true))UnityEngine.Object.DestroyImmediate(c);
   foreach(var r in target.GetComponentsInChildren<SkinnedMeshRenderer>(true))UnityEngine.Object.DestroyImmediate(r);
   var native=target.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("L_")).ToDictionary(t=>t.name);
   var align=Frame(target.transform)*Frame(source.transform).inverse;
   var holder=new GameObject("Glove Meshes");holder.transform.SetParent(target.transform,false);
   int count=0;float maxRestError=0,maxMotion=0;
   foreach(var src in source.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
    var mesh=UnityEngine.Object.Instantiate(src.sharedMesh);mesh.name="GloveMesh_"+count;
    Matrix4x4 x=holder.transform.worldToLocalMatrix*align*src.transform.localToWorldMatrix;
    var vertices=mesh.vertices; for(int i=0;i<vertices.Length;i++)vertices[i]=x.MultiplyPoint3x4(vertices[i]);mesh.vertices=vertices;
    var normals=mesh.normals;var normalMatrix=x.inverse.transpose;for(int i=0;i<normals.Length;i++)normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;mesh.normals=normals;
    var tangents=mesh.tangents;for(int i=0;i<tangents.Length;i++){var t=tangents[i];var v=x.MultiplyVector(new Vector3(t.x,t.y,t.z)).normalized;tangents[i]=new Vector4(v.x,v.y,v.z,t.w);}mesh.tangents=tangents;
    var bones=src.bones.Select(b=>b && native.ContainsKey(b.name)?native[b.name]:throw new Exception("Unmapped bone: "+(b?b.name:"null"))).ToArray();
    mesh.bindposes=bones.Select(b=>b.worldToLocalMatrix*holder.transform.localToWorldMatrix).ToArray();mesh.RecalculateBounds();
    AssetDatabase.CreateAsset(mesh,Out+"/Mesh_"+count+".asset");
    var go=new GameObject(src.name);go.transform.SetParent(holder.transform,false);var dst=go.AddComponent<SkinnedMeshRenderer>();dst.sharedMesh=mesh;dst.bones=bones;dst.rootBone=native["L_Wrist"];dst.sharedMaterials=src.sharedMaterials;dst.updateWhenOffscreen=true;dst.localBounds=new Bounds(mesh.bounds.center,mesh.bounds.size+Vector3.one*.15f);
    var ctl=go.AddComponent<XRHandMeshController>();ctl.handTrackingEvents=events;ctl.handMeshRenderer=dst;
    var bake=new Mesh();dst.BakeMesh(bake);var rest=bake.vertices;
    if(rest.Length!=vertices.Length)throw new Exception("Bake vertex count differs.");
    for(int i=0;i<rest.Length;i++)maxRestError=Mathf.Max(maxRestError,Vector3.Distance(rest[i],vertices[i]));
    var finger=native["L_IndexProximal"];var rotation=finger.localRotation;finger.localRotation=rotation*Quaternion.Euler(25,0,0);dst.BakeMesh(bake);var moved=bake.vertices;
    for(int i=0;i<moved.Length;i++)maxMotion=Mathf.Max(maxMotion,Vector3.Distance(moved[i],rest[i]));
    finger.localRotation=rotation;UnityEngine.Object.DestroyImmediate(bake);count++;
   }
   if(maxRestError>.0002f || maxMotion<.0001f || maxMotion>.2f)throw new Exception($"Deformation validation failed: rest={maxRestError}, motion={maxMotion}");
   var saved=PrefabUtility.SaveAsPrefabAsset(target,Out+"/LeftGlove_Tracked.prefab");
   UnityEngine.Object.DestroyImmediate(target);target=null;UnityEngine.Object.DestroyImmediate(source);source=null;
   // Keep the user's old scene objects, disabling them reversibly after the replacement is ready.
   var old=UnityEngine.Object.FindObjectsByType<XRHandTrackingEvents>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault(e=>e.gameObject.scene.IsValid() && e.gameObject.name=="Left Hand Tracking");
   var instance=(GameObject)PrefabUtility.InstantiatePrefab(saved);
   Undo.RegisterCreatedObjectUndo(instance,"Create tracked glove test");
   if(old){instance.transform.SetParent(old.transform.parent,false);instance.transform.localPosition=old.transform.localPosition;instance.transform.localRotation=old.transform.localRotation;instance.transform.localScale=old.transform.localScale;Undo.RecordObject(old.gameObject,"Disable old hand for glove test");old.gameObject.SetActive(false);}
   Selection.activeGameObject=instance;EditorSceneManager.MarkSceneDirty(instance.scene);AssetDatabase.SaveAssets();
   File.WriteAllText(Report,$"PASS\nRenderers: {count}\nMapped bones: {native.Count}\nMax rest vertex error (m): {maxRestError}\nFinger motion (m): {maxMotion}\nPrefab: {Out}/LeftGlove_Tracked.prefab\nScene: {instance.scene.path}\nScene connection is unsaved for review.\nVision Pro hardware tracking not tested.\n");
   Debug.Log("Tracked glove created and deformation test passed. See "+Report);
  }catch(Exception ex){File.WriteAllText(Report,"FAIL\n"+ex);Debug.LogException(ex);}
  finally{if(target)UnityEngine.Object.DestroyImmediate(target);if(source)UnityEngine.Object.DestroyImmediate(source);}
 }
}
