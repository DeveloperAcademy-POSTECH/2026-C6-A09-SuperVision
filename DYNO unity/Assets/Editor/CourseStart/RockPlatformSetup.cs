#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class RockPlatformSetup
{
    const string Folder="Assets/Art/RockPlatform/";
    const string Prefab="Assets/Resources/DioramaRockPlatform.prefab";
    [MenuItem("Tools/SuperVision/Environment/Prepare Diorama Rock Platform")]
    public static void Prepare()
    {
        var normal=(TextureImporter)AssetImporter.GetAtPath(Folder+"Rock_Platform_Normal.png");
        normal.textureType=TextureImporterType.NormalMap; normal.SaveAndReimport();
        var color=(TextureImporter)AssetImporter.GetAtPath(Folder+"Rock_Platform_BaseColor.png");
        color.sRGBTexture=true; color.SaveAndReimport();
        var importer=(ModelImporter)AssetImporter.GetAtPath(Folder+"Rock_Platform.fbx");
        importer.importAnimation=false; importer.addCollider=false; importer.SaveAndReimport();
        const string materialPath=Folder+"RockPlatform.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if(material==null) {material=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(material,materialPath);}
        material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"Rock_Platform_BaseColor.png"));
        material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"Rock_Platform_Normal.png"));
        material.EnableKeyword("_NORMALMAP");material.SetFloat("_Smoothness",.18f);
        var root=new GameObject("Diorama rock platform — top centred");
        try {
            var model=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"Rock_Platform.fbx"),root.transform);
            var renderers=model.GetComponentsInChildren<MeshRenderer>();
            if(renderers.Length==0)throw new InvalidOperationException("Rock platform has no mesh");
            var bounds=renderers[0].bounds;
            foreach(var r in renderers){bounds.Encapsulate(r.bounds);var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++)mats[i]=material;r.sharedMaterials=mats;}
            // Fit against the flat top, not the broader lower steps of the pedestal.
            bool found=false;var top=new Bounds();
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())foreach(var vertex in filter.sharedMesh.vertices) {
                var p=filter.transform.TransformPoint(vertex);
                if(p.y<bounds.max.y-bounds.size.y*.01f)continue;
                if(!found){top=new Bounds(p,Vector3.zero);found=true;}else top.Encapsulate(p);
            }
            float width=Mathf.Min(top.size.x,top.size.z);
            if(!found||width<.0001f)throw new InvalidOperationException("Rock platform flat top is invalid");
            float scale=1/width;
            model.transform.localScale*=scale;
            model.transform.localPosition=-new Vector3(top.center.x,bounds.max.y,top.center.z)*scale;
            PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            EditorUtility.SetDirty(material);AssetDatabase.SaveAssets();
            Debug.Log("ROCK_PLATFORM_READY bounds="+bounds+" top="+top+" top surface normalized to 1m; prefab="+Prefab);
        } finally {UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
