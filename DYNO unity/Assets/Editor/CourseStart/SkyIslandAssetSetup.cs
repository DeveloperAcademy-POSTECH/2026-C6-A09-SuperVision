#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
public static class SkyIslandAssetSetup
{
    [MenuItem("Tools/SuperVision/Sky Islands/Bake supplied models")]
    public static void Bake(){
        if(!AssetDatabase.IsValidFolder("Assets/Resources/SkyIslands"))AssetDatabase.CreateFolder("Assets/Resources","SkyIslands");
        for(int i=1;i<=3;i++){
            string name="Island_"+i.ToString("00"), folder="Assets/Art/SkyIslands/Island_"+i.ToString("00")+"/";
            var modelImporter=(ModelImporter)AssetImporter.GetAtPath(folder+name+".fbx");
            if(modelImporter.importAnimation || modelImporter.materialImportMode!=ModelImporterMaterialImportMode.None){
                modelImporter.importAnimation=false;modelImporter.materialImportMode=ModelImporterMaterialImportMode.None;modelImporter.SaveAndReimport();
            }
            var normal=(TextureImporter)AssetImporter.GetAtPath(folder+name+"_Normal.png");
            if(normal.textureType!=TextureImporterType.NormalMap){normal.textureType=TextureImporterType.NormalMap;normal.SaveAndReimport();}
            string materialPath=folder+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null){material=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(material,materialPath);}
            material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(folder+name+"_BaseColor.png"));
            material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(folder+name+"_Normal.png"));
            material.EnableKeyword("_NORMALMAP");material.SetFloat("_Smoothness",.12f);
            SuperVision.CourseStart.SkyIslandBackdrop.ConfigureFadeMaterial(material, writesDepth: false);
            EditorUtility.SetDirty(material);
            var root=new GameObject(name);
            try{
                var model=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder+name+".fbx"),root.transform);
                var rs=model.GetComponentsInChildren<Renderer>();
                if(rs.Length==0)throw new InvalidOperationException(name+" has no renderers");
                var b=rs[0].bounds;foreach(var r in rs){b.Encapsulate(r.bounds);var mats=r.sharedMaterials;for(int j=0;j<mats.Length;j++)mats[j]=material;r.sharedMaterials=mats;}
                float width=Mathf.Max(b.size.x,b.size.z);
                if(width<.001f)throw new InvalidOperationException(name+" has invalid dimensions");
                model.transform.localPosition=(model.transform.localPosition-b.center)/width;
                model.transform.localScale/=width;
                foreach(var c in model.GetComponentsInChildren<Collider>())UnityEngine.Object.DestroyImmediate(c);
                PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/SkyIslands/"+name+".prefab");
                Debug.Log("SKY_ISLAND_BAKED "+name+" original="+b.size+" footprint=1m; no colliders");
            }finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        CreateBackdrop();
        AssetDatabase.SaveAssets();
    }
    [MenuItem("Tools/SuperVision/Sky Islands/Apply 360 layout")]
    public static void ApplySurroundLayout() => CreateBackdrop(true);

    // Imports preserve designer edits; the explicit 360 command replaces the layout.
    public static void CreateBackdrop(bool replace = false)
    {
        const string path = "Assets/Resources/SkyIslands/Backdrop.prefab";
        if (!replace && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
        var root = new GameObject("Distant sky islands");
        try
        {
            root.AddComponent<SuperVision.CourseStart.SkyIslandBackdrop>();
            // Preserve the six authored placements; add one island in the open course-right sector.
            // Vary apparent size as well as physical scale; avoid an evenly spaced ring.
            // 0 degrees is course-forward, with the central hold corridor left clear.
            // Balance the headset view: right medium island at +27 degrees; both
            // large left-side islands farther away, preserving the front-left island scale; all other islands enlarged by 1.5x.
            var angles = new[] { 30f, 27f, 142f, 213f, 236f, 314f, 90f };
            var distances = new[] { 61f, 43f, 64f, 62f, 66f, 52f, 50f };
            var heights = new[] { 12f, 2f, 6f, 15f, -12f, -4f, 6f };
            var widths = new[] { 4.5f, 10.5f, 8.25f, 18f, 3.75f, 16f, 12f };
            var yaws = new[] { 27f, 143f, -58f, 216f, 76f, -21f, -35f };
            var models = new[] { 1, 3, 2, 1, 2, 3, 2 };
            for (int i = 0; i < angles.Length; i++)
            {
                var prefab = Resources.Load<GameObject>("SkyIslands/Island_" + models[i].ToString("00"));
                if (prefab == null) throw new InvalidOperationException("Bake all three island models first.");
                var island = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                island.name = "Island_" + models[i].ToString("00") + "_" + (i + 1).ToString("00");
                float angle = angles[i] * Mathf.Deg2Rad;
                island.transform.localPosition = new Vector3(Mathf.Sin(angle) * distances[i], heights[i], Mathf.Cos(angle) * distances[i]);
                island.transform.localRotation = Quaternion.Euler(0, yaws[i], 0);
                island.transform.localScale = Vector3.one * widths[i];
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log("SKY_ISLAND_LAYOUT_CREATED: 7 decorative islands with irregular spacing and varied sizes, no course/hold changes");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
    [MenuItem("Tools/SuperVision/Sky Islands/Preview supplied models")]
    public static void PreviewModels(){
        var preview=new PreviewRenderUtility();
        try{
            for(int i=1;i<=3;i++){
                var go=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SkyIslands/Island_"+i.ToString("00")));
                go.transform.position=Vector3.right*(i-2)*1.4f;
                preview.AddSingleGO(go);
                var rs=go.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;
                foreach(var r in rs){b.Encapsulate(r.bounds);if(r.sharedMaterial.GetTexture("_BaseMap")==null || r.sharedMaterial.GetTexture("_BumpMap")==null)throw new Exception("Missing island textures");}
                if(Mathf.Abs(Mathf.Max(b.size.x,b.size.z)-1)>.001f || go.GetComponentsInChildren<Collider>().Length!=0)throw new Exception("Invalid island bounds/colliders");
                long triangles=0;foreach(var f in go.GetComponentsInChildren<MeshFilter>())triangles+=(long)f.sharedMesh.GetIndexCount(0)/3;
                Debug.Log("SKY_ISLAND_ASSET_PASS "+i+" bounds="+b.size+" triangles="+triangles);
            }
            preview.lights[0].intensity=1.4f;preview.lights[0].transform.rotation=Quaternion.Euler(40,25,0);
            preview.lights[1].intensity=.7f;preview.ambientColor=new Color(.5f,.5f,.5f);
            preview.BeginStaticPreview(new Rect(0,0,1440,700));
            preview.camera.transform.position=new Vector3(2,1.7f,-6);
            preview.camera.transform.LookAt(Vector3.zero);preview.camera.fieldOfView=32;
            preview.camera.nearClipPlane=.01f;preview.camera.farClipPlane=30;preview.camera.aspect=1440f/700;
            preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.33f,.48f,.62f);
            preview.Render(true);var png=preview.EndStaticPreview();
            System.IO.File.WriteAllBytes("/private/tmp/sky-islands-models.png",png.EncodeToPNG());UnityEngine.Object.DestroyImmediate(png);
        }finally{preview.Cleanup();}
    }

}
#endif
