#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using SuperVision.MountainMinimap;

// Bake once in the Editor: runtime does not require readable FBX meshes or 65 extra draw calls.
public static class DioramaEntryPresentationSetup
{
    public static void Bake()
    {
        GameObject instance=null;
        try
        {
            instance=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("DioramaMinimap"));
            var parts=new List<CombineInstance>();
            foreach(var filter in instance.GetComponentsInChildren<MeshFilter>()) {
                if(filter.GetComponentInParent<DioramaMapAsset>()==null)continue;
                for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)parts.Add(new CombineInstance {
                    mesh=filter.sharedMesh,subMeshIndex=sub,
                    transform=instance.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix
                });
            }
            var mesh=new Mesh { name="Diorama entry smooth outline" };
            mesh.CombineMeshes(parts.ToArray(),true,true);
            var vertices=mesh.vertices;
            var normals=mesh.normals;
            var sums=new Dictionary<Vector3Int,Vector3>();
            var keys=new Vector3Int[vertices.Length];
            for(int i=0;i<vertices.Length;i++) {
                var v=vertices[i]*10000;
                keys[i]=new Vector3Int(Mathf.RoundToInt(v.x),Mathf.RoundToInt(v.y),Mathf.RoundToInt(v.z));
                sums.TryGetValue(keys[i],out var normal);sums[keys[i]]=normal+normals[i];
            }
            for(int i=0;i<normals.Length;i++)normals[i]=sums[keys[i]].normalized;
            mesh.normals=normals;
            // Account for the maximum 5 mm world-space expansion at the intro scale.
            var bounds=mesh.bounds;bounds.Expand(.12f);mesh.bounds=bounds;
            const string path="Assets/Resources/DioramaEntryOutline.asset";
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing==null)AssetDatabase.CreateAsset(mesh,path);
            else {EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);}
            AssetDatabase.SaveAssets();
            Debug.Log("DIORAMA_ENTRY_OUTLINE_BAKED parts="+parts.Count+" vertices="+vertices.Length);
            EditorApplication.Exit(0);
        }
        catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        finally {if(instance!=null)UnityEngine.Object.DestroyImmediate(instance);}
    }
}
#endif
