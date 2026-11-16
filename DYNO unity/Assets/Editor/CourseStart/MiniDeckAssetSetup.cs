#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// MiniDeck02 replaces the model/colour texture at the existing asset paths and GUIDs.
// Builds use the same PlayerMiniDeck prefab; runtime placement/fading are unchanged.
[InitializeOnLoad]
public static class MiniDeckAssetSetup
{
    const string Folder="Assets/Models/MiniDeck/", Prefab="Assets/Resources/PlayerMiniDeck.prefab";
    static MiniDeckAssetSetup(){EditorApplication.delayCall+=Ensure;}
    static void Ensure(){
        if(EditorApplication.isCompiling || EditorApplication.isUpdating){EditorApplication.delayCall+=Ensure;return;}
        if(!EditorApplication.isPlayingOrWillChangePlaymode && AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)==null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"MiniDeck.fbx")!=null)Bake();
    }
    [MenuItem("Tools/SuperVision/Bake user MiniDeck")]
    public static void Bake(){
        GameObject root=null;
        try {
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(shader==null)throw new InvalidOperationException("URP Lit shader is missing");
            const string matPath=Folder+"MiniDeck.mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if(mat==null){mat=new Material(shader);AssetDatabase.CreateAsset(mat,matPath);}
            mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"MiniDeck_BaseColor.png"));
            // The replacement includes only a colour map. The old model's normal map
            // has a different UV layout and must not be applied to MiniDeck02.
            mat.SetTexture("_BumpMap",null);
            mat.DisableKeyword("_NORMALMAP");mat.SetFloat("_Smoothness",.2f);
            EditorUtility.SetDirty(mat);
            root=new GameObject("Player MiniDeck");
            var model=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"MiniDeck.fbx"),root.transform);
            var renderers=model.GetComponentsInChildren<Renderer>();
            if(renderers.Length==0)throw new InvalidOperationException("MiniDeck has no renderers");
            var bounds=renderers[0].bounds;
            foreach(var r in renderers){bounds.Encapsulate(r.bounds);var materials=r.sharedMaterials;for(int i=0;i<materials.Length;i++)materials[i]=mat;r.sharedMaterials=materials;}
            float width=Mathf.Max(bounds.size.x,bounds.size.z);
            if(width<.001f)throw new InvalidOperationException("MiniDeck has invalid dimensions");
            // Normalize the footprint to one metre; the runtime controls the final width.
            model.transform.localPosition-=new Vector3(bounds.center.x,bounds.max.y,bounds.center.z);
            model.transform.localScale/=width;model.transform.localPosition/=width;
            foreach(var c in model.GetComponentsInChildren<Collider>())UnityEngine.Object.DestroyImmediate(c);
            PrefabUtility.SaveAsPrefabAsset(root,Prefab);AssetDatabase.SaveAssets();
            Debug.Log("MINIDECK_BAKED sourceBounds="+bounds+" normalizedWidth=1m no colliders");
        }catch(Exception e){Debug.LogException(e);}
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);}
    }
    [MenuItem("Tools/SuperVision/Verify and preview user MiniDeck")]
    public static void VerifyAndPreview(){
        var prefab=Resources.Load<GameObject>("PlayerMiniDeck");
        if(prefab==null)throw new InvalidOperationException("Bake MiniDeck first");
        var parent=new GameObject("Footplate verification parent");
        var instance=UnityEngine.Object.Instantiate(prefab);
        try {
            if(instance.GetComponentsInChildren<Collider>(true).Length!=0)throw new Exception("Visual plate must not affect physics");
            parent.transform.SetPositionAndRotation(new Vector3(2,1,3),Quaternion.Euler(0,35,0));
            var modelBounds=instance.GetComponentInChildren<Renderer>().bounds;
            if(Mathf.Abs(Mathf.Max(modelBounds.size.x,modelBounds.size.z)-1)>.001f || Mathf.Abs(modelBounds.max.y)>.001f)
                throw new Exception("Prefab footprint/top normalization is incorrect");
            var plate=instance.AddComponent<SuperVision.CourseStart.UserFootplate>();
            var head=new Vector3(2,1.4f,3);
            plate.Initialize(parent.transform,head,.2f,Quaternion.Euler(0,35,0),.72f,.02f,.15f);
            if(Vector3.Distance(instance.transform.localScale,Vector3.one*.72f)>.0001f)
                throw new Exception("Footplate must be uniformly 0.6 times its previous 1.2m width");
            if(instance.activeSelf)throw new Exception("Plate leaked before forest reveal");
            plate.SetVisible(true);
            var meshRenderer=instance.GetComponentInChildren<Renderer>();
            var original=Resources.Load<GameObject>("PlayerMiniDeck").GetComponentInChildren<Renderer>().sharedMaterial;
            plate.StepPresentation(true,.3f);
            if(Mathf.Abs(plate.Opacity-.5f)>.001f)throw new Exception("Half fade should take half the configured duration");
            if(original.GetFloat("_Surface")!=0)throw new Exception("Shared asset material was changed");
            plate.StepPresentation(true,.3f);
            if(plate.Opacity!=0 || meshRenderer.enabled)throw new Exception("Landing must fully hide the plate");
            plate.StepPresentation(false,.15f);float reversing=plate.Opacity;
            plate.StepPresentation(true,.075f);
            if(!(plate.Opacity>0 && plate.Opacity<reversing))throw new Exception("Interrupted fade must reverse smoothly");
            plate.StepPresentation(false,.6f);
            if(plate.Opacity!=1 || !meshRenderer.enabled)throw new Exception("Next ascent restores the plate");
            foreach(SuperVision.ExperimentalClimb.SummitTopOut.Stage phase in System.Enum.GetValues(typeof(SuperVision.ExperimentalClimb.SummitTopOut.Stage))){
                bool moving=phase==SuperVision.ExperimentalClimb.SummitTopOut.Stage.Automatic || phase==SuperVision.ExperimentalClimb.SummitTopOut.Stage.Jumping || phase==SuperVision.ExperimentalClimb.SummitTopOut.Stage.Landed;
                if(SuperVision.CourseStart.UserFootplate.SummitVisibility(true,phase,0)!=moving)
                    throw new Exception("Holding the cliff edge without rising must keep footing visible");
                if(SuperVision.CourseStart.UserFootplate.SummitVisibility(false,phase,.2f))
                    throw new Exception("Jump-only/absent cliff must never hide footing");
            }
            foreach(float pull in new[]{.01f,.2f,1f})
                if(SuperVision.CourseStart.UserFootplate.SummitVisibility(true,SuperVision.ExperimentalClimb.SummitTopOut.Stage.Pulling,pull))
                    throw new Exception("Manual cliff pulling must retain footing until automatic top-out starts");
            if(SuperVision.CourseStart.UserFootplate.SummitVisibility(true,SuperVision.ExperimentalClimb.SummitTopOut.Stage.Pulling,-.01f))
                throw new Exception("Moving down from the edge is not an ascent");
            var expected=new Vector3(2,.22f,3)-Quaternion.Euler(0,35,0)*Vector3.forward*.15f;
            if(Vector3.Distance(instance.transform.position,expected)>.0001f)throw new Exception("Floor/head placement mismatch");
            var before=instance.transform.position;
            var scenery=new GameObject("Descending scenery");scenery.transform.SetParent(parent.transform);scenery.transform.localPosition=Vector3.down*20;
            if(Vector3.Distance(before,instance.transform.position)>.0001f)throw new Exception("Footplate descended with scenery");
            plate.SetVisible(false);
            if(instance.activeSelf)throw new Exception("Hidden plate remained active");
            Debug.Log("USER_FOOTPLATE_PASS 0.72m uniform scale/15cm course-back offset/floor alignment/entry visibility/scenery independence/no colliders/real-cliff-only fade");
        }finally{UnityEngine.Object.DestroyImmediate(instance);UnityEngine.Object.DestroyImmediate(parent);}
        var utility=new PreviewRenderUtility();GameObject visual=null;
        try {
            visual=UnityEngine.Object.Instantiate(prefab);utility.AddSingleGO(visual);
            utility.camera.transform.position=new Vector3(1.5f,1.35f,-1.6f);
            utility.camera.transform.LookAt(new Vector3(0,-.04f,0));
            utility.camera.nearClipPlane=.01f;utility.camera.farClipPlane=20;
            utility.camera.clearFlags=CameraClearFlags.SolidColor;utility.camera.backgroundColor=new Color(.16f,.19f,.22f);
            utility.lights[0].intensity=1.2f;utility.lights[0].transform.rotation=Quaternion.Euler(40,30,0);
            utility.lights[1].intensity=.6f;utility.ambientColor=Color.gray;
            utility.BeginStaticPreview(new Rect(0,0,900,650));
            utility.camera.fieldOfView=35;utility.camera.aspect=900f/650;
            utility.Render(true);
            var image=utility.EndStaticPreview();System.IO.File.WriteAllBytes("/private/tmp/dyno-minideck-preview.png",image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("USER_FOOTPLATE_PREVIEW /private/tmp/dyno-minideck-preview.png");
        }finally{utility.Cleanup();}
    }

}
#endif
