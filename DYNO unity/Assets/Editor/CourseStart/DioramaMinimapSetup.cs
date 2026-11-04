#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using SuperVision.MountainMinimap;
public static class DioramaMinimapSetup {
 public static void Run() {
  try {
   const string path="Assets/Art/Minimap/DYNO_Diorama.fbx";
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
   var root=new GameObject("Diorama minimap");
   var model=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path),root.transform);
   var renderers=model.GetComponentsInChildren<MeshRenderer>();
   var bounds=renderers[0].bounds; foreach(var r in renderers) bounds.Encapsulate(r.bounds);
   float scale=1.7f/bounds.size.y;model.transform.localScale*=scale;
   model.transform.localPosition=-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)*scale;
   Debug.Log("DIORAMA_BOUNDS "+bounds);
   var shader=Shader.Find("Universal Render Pipeline/Lit");
   foreach(var original in renderers.SelectMany(r=>r.sharedMaterials).Distinct().ToArray()) {
    var material=new Material(shader);material.color=original.color;material.SetFloat("_Smoothness",.15f);
    string materialPath="Assets/Art/Minimap/"+original.name+".mat";
    var saved=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
    if(saved==null) AssetDatabase.CreateAsset(material,materialPath);
    else {EditorUtility.CopySerialized(material,saved);UnityEngine.Object.DestroyImmediate(material);material=saved;}
    foreach(var r in renderers)r.sharedMaterials=r.sharedMaterials.Select(m=>m==original?material:m).ToArray();
   }
   var rock=renderers.Single(r=>r.name=="Cliff_Main_Rock");
   var collider=rock.gameObject.AddComponent<MeshCollider>();collider.sharedMesh=rock.GetComponent<MeshFilter>().sharedMesh;
   Physics.SyncTransforms();
   var b=rock.bounds; var route=new Vector3[17];
   for(int i=0;i<route.Length;i++) {
    float t=i/(float)(route.Length-1);float x=b.center.x+Mathf.Sin(t*Mathf.PI*3)*b.size.x*.13f;
    float y=Mathf.Lerp(b.min.y+.03f,b.max.y-.025f,t);
    if(!collider.Raycast(new Ray(new Vector3(x,y,b.max.z+1),Vector3.back),out var hit,3))throw new Exception("Route misses cliff at "+i);
    route[i]=hit.point+Vector3.forward*.025f;
   }
   UnityEngine.Object.DestroyImmediate(collider);
   root.AddComponent<DioramaMapAsset>().route=route;
   PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/DioramaMinimap.prefab");
   UnityEngine.Object.DestroyImmediate(root);AssetDatabase.SaveAssets();
   Debug.Log("DIORAMA_SETUP_PASSED");EditorApplication.Exit(0);
  }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
 }
}
#endif
