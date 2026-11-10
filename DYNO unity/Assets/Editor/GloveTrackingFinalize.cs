using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class GloveTrackingFinalize {
 
 static void Finish(){
  if(SessionState.GetBool("DYNO.GloveFinalize.V1",false))return;
  if(EditorApplication.isUpdating||EditorApplication.isCompiling){EditorApplication.delayCall+=Finish;return;}
  SessionState.SetBool("DYNO.GloveFinalize.V1",true);
  const string path="Assets/Models/Hand/TrackedGlove/LeftGlove_Tracked.prefab";
  if(!File.Exists(path))return;
  var root=PrefabUtility.LoadPrefabContents(path);
  if(!root.GetComponent<GloveTrackingSpace>())root.AddComponent<GloveTrackingSpace>();
  PrefabUtility.SaveAsPrefabAsset(root,path);PrefabUtility.UnloadPrefabContents(root);
  var target=Object.FindObjectsByType<UnityEngine.XR.Hands.XRHandTrackingEvents>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault(x=>x.name=="LeftGlove_Tracked");
  if(target){
   if(!target.GetComponent<GloveTrackingSpace>())Undo.AddComponent<GloveTrackingSpace>(target.gameObject);
   foreach(var go in target.gameObject.scene.GetRootGameObjects())if(go.name=="LeftGlove_Unity"){Undo.RecordObject(go,"Hide untracked preview glove");go.SetActive(false);}
   var scene=target.gameObject.scene;
   if(File.Exists(scene.path))File.Copy(scene.path,"/Users/bibi/Documents/ChatGPT/챌6/glove_v3/Forest_before_connection.unity",true);
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   File.AppendAllText("/Users/bibi/Documents/ChatGPT/챌6/glove_v3/unity_validation.txt","Tracking-space follower installed; scene saved; untracked preview disabled.\n");
  }
 }
}
