#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

public static class SummitCharacterAssetSetup
{
    const string Art="Assets/Art/SummitCharacters/", ResourcesFolder="Assets/Resources/SummitCharacters/";
    static readonly string[] Folders={"Cha06","Cha05","Cha10","Cha04"};
    static readonly string[] Names={"Orange_Wedge","Green_Pockets","Peach_Knob","Teal_Crescent"};
    public const float CharacterHeight=.25f;
    static readonly float[] SizeMultipliers={1.15f,.9f,.9f,1.15f};
    [MenuItem("Tools/SuperVision/Bake summit characters")]
    public static void Bake()
    {
        if(!AssetDatabase.IsValidFolder("Assets/Resources/SummitCharacters"))AssetDatabase.CreateFolder("Assets/Resources","SummitCharacters");
        for(int i=0;i<Names.Length;i++)BakeOne(Folders[i],Names[i]);
        var group=new GameObject("SummitCharacters");
        try
        {
            // Fixed authored irregularity: two on either side, varied depth and spacing.
            var positions=new[]{new Vector3(-.70f,0,.10f),new Vector3(-.27f,0,-.29f),new Vector3(.29f,0,-.26f),new Vector3(.73f,0,.04f)};
            for(int i=0;i<Names.Length;i++)
            {
                var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ResourcesFolder+Names[i]+".prefab"),group.transform);
                model.name=Names[i];model.transform.localPosition=positions[i];model.transform.localScale=Vector3.one*(CharacterHeight*SizeMultipliers[i]);
                // Eyes face source +Z. Aim at the player standing before the flag.
                var towardPlayer=new Vector3(-.04f,0,-.68f)-positions[i];
                model.transform.localRotation=Quaternion.LookRotation(towardPlayer,Vector3.up);
            }
            PrefabUtility.SaveAsPrefabAsset(group,"Assets/Resources/SummitCharacters.prefab");AssetDatabase.SaveAssets();
            Debug.Log("SUMMIT_CHARACTERS_BAKED 4 animated characters, individual display sizes, irregular left/right placements");
        }
        finally{UnityEngine.Object.DestroyImmediate(group);}
    }
    [MenuItem("Tools/SuperVision/Bake checkpoint characters")]
    public static void BakeCheckpointCharacters()
    {
        const string output="Assets/Resources/CheckpointCharacters/";
        if(!AssetDatabase.IsValidFolder("Assets/Resources/CheckpointCharacters"))AssetDatabase.CreateFolder("Assets/Resources","CheckpointCharacters");
        BakeOne("Cha07","Blue_Facet",output);
        BakeOne("Cha12","Purple_Crimp",output);
        AssetDatabase.SaveAssets();
        Debug.Log("CHECKPOINT_CHARACTERS_BAKED original idle rigs and materials");
    }
    static Material BodyMaterial(string folder,string name)
    {
        string prefix=Art+folder+"/"+name;
        var importer=(TextureImporter)AssetImporter.GetAtPath(prefix+"_Normal.png");
        if(importer.textureType!=TextureImporterType.NormalMap){importer.textureType=TextureImporterType.NormalMap;importer.SaveAndReimport();}
        var roughness=(TextureImporter)AssetImporter.GetAtPath(prefix+"_Roughness.png");
        bool readable=roughness.isReadable;bool srgb=roughness.sRGBTexture;
        Texture2D packed=null;
        try
        {
            roughness.isReadable=true;roughness.sRGBTexture=false;roughness.SaveAndReimport();
            var source=AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_Roughness.png");
            var pixels=source.GetPixels32();for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(0,0,0,(byte)(255-pixels[i].r));
            packed=new Texture2D(source.width,source.height,TextureFormat.RGBA32,false,true);packed.SetPixels32(pixels);packed.Apply();
            File.WriteAllBytes(prefix+"_MetallicSmoothness.png",packed.EncodeToPNG());
        }
        finally
        {
            if(packed!=null)UnityEngine.Object.DestroyImmediate(packed);
            roughness.isReadable=readable;roughness.sRGBTexture=srgb;roughness.SaveAndReimport();
        }
        AssetDatabase.ImportAsset(prefix+"_MetallicSmoothness.png");
        var packedImporter=(TextureImporter)AssetImporter.GetAtPath(prefix+"_MetallicSmoothness.png");
        packedImporter.sRGBTexture=false;packedImporter.alphaSource=TextureImporterAlphaSource.FromInput;packedImporter.SaveAndReimport();
        var material=MaterialAt(prefix+".mat");
        material.SetColor("_BaseColor",Color.white);material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_BaseColor.png"));
        material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_Normal.png"));material.EnableKeyword("_NORMALMAP");
        material.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_MetallicSmoothness.png"));material.EnableKeyword("_METALLICSPECGLOSSMAP");
        material.SetFloat("_Metallic",0);material.SetFloat("_Smoothness",1);EditorUtility.SetDirty(material);return material;
    }
    static Material MaterialAt(string path)
    {
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(material==null){var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)throw new Exception("URP Lit missing");material=new Material(shader);AssetDatabase.CreateAsset(material,path);}
        return material;
    }
    static void BakeOne(string folder,string name,string outputFolder=ResourcesFolder)
    {
        string sourcePath=Art+folder+"/"+name+".fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(sourcePath);
        // Keep the supplied 1..91 frame take (30fps/3s) and repeat it unchanged.
        var takes=importer.defaultClipAnimations;
        if(takes.Length!=1)throw new Exception("Expected one supplied idle take: "+name);
        takes[0].loopTime=true;importer.clipAnimations=takes;importer.importAnimation=true;importer.SaveAndReimport();
        AnimationClip idle=null;
        foreach(var asset in AssetDatabase.LoadAllAssetsAtPath(sourcePath))
            if(asset is AnimationClip clip && !clip.name.StartsWith("__preview__")){idle=clip;break;}
        if(idle==null)throw new Exception("Supplied idle animation missing: "+name);
        string controllerPath=outputFolder+name+".controller";
        var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if(controller==null)controller=AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        var machine=controller.layers[0].stateMachine;
        var state=machine.states.Length==0?machine.AddState("Idle"):machine.states[0].state;
        state.motion=idle;state.speed=1;machine.defaultState=state;EditorUtility.SetDirty(controller);
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
        var root=new GameObject(name);
        try
        {
            // Preserve the rig and skin weights; a static mesh would discard the animation.
            var instance=UnityEngine.Object.Instantiate(source,root.transform,false);instance.name=name+" animated model";
            var bounds=BoundsOf(instance);
            if(bounds.size.y<.001f)throw new Exception("Invalid character height: "+name);
            var bottom=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            instance.transform.localPosition=(instance.transform.localPosition-bottom)/bounds.size.y;
            instance.transform.localScale/=bounds.size.y;
            var body=BodyMaterial(folder,name);
            foreach(var renderer in instance.GetComponentsInChildren<Renderer>())
            {
                var slots=renderer.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                {
                    var original=slots[i];var material=body;
                    if(original!=null && original.name.IndexOf("Eye",StringComparison.OrdinalIgnoreCase)>=0)
                    {
                        material=MaterialAt(Art+folder+"/"+name+"_Eyes.mat");
                        material.SetColor("_BaseColor",original.HasProperty("_BaseColor")?original.GetColor("_BaseColor"):original.HasProperty("_Color")?original.color:Color.white);
                        material.SetTexture("_BaseMap",original.mainTexture);material.SetFloat("_Smoothness",.4f);EditorUtility.SetDirty(material);
                    }
                    slots[i]=material;
                }
                renderer.sharedMaterials=slots;renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            var animator=instance.GetComponent<Animator>();if(animator==null)animator=instance.AddComponent<Animator>();
            animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            foreach(var collider in root.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(collider);
            foreach(var bodyComponent in root.GetComponentsInChildren<Rigidbody>(true))UnityEngine.Object.DestroyImmediate(bodyComponent);
            PrefabUtility.SaveAsPrefabAsset(root,outputFolder+name+".prefab");
            // Remove the obsolete generated frozen mesh, retaining the original FBX.
            if(AssetDatabase.LoadAssetAtPath<Mesh>(outputFolder+name+".asset")!=null)AssetDatabase.DeleteAsset(outputFolder+name+".asset");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    static Bounds BoundsOf(GameObject value)
    {
        var renderers=value.GetComponentsInChildren<Renderer>();
        if(renderers.Length==0)throw new Exception("No character renderers");
        var bounds=new Bounds();bool first=true;
        foreach(var renderer in renderers)
        {
            if(renderer is SkinnedMeshRenderer skin)
            {
                var mesh=new Mesh();
                try
                {
                    // Compensate the FBX renderer scale before applying its full transform.
                    skin.BakeMesh(mesh,true);
                    foreach(var vertex in mesh.vertices)
                    {
                        var point=skin.transform.TransformPoint(vertex);
                        if(first){bounds=new Bounds(point,Vector3.zero);first=false;}else bounds.Encapsulate(point);
                    }
                }
                finally{UnityEngine.Object.DestroyImmediate(mesh);}
            }
            else {if(first){bounds=renderer.bounds;first=false;}else bounds.Encapsulate(renderer.bounds);}
        }
        return bounds;
    }
    [MenuItem("Tools/SuperVision/Verify and preview summit characters")]
    public static void VerifyAndPreview()
    {
        var root=new GameObject("Summit fixture");
        try
        {
            root.transform.SetPositionAndRotation(new Vector3(1,2,3),Quaternion.Euler(0,35,0));
            var marker=SuperVision.ExperimentalClimb.SummitFlagMarker.Place(root.transform,root.transform);
            var expected=root.transform.TransformPoint(SuperVision.ExperimentalClimb.SummitFlagMarker.BaseInCourse);
            if(Vector3.Distance(marker.transform.position,expected)>.0001f)throw new Exception("Summit position changed");
            var flag=marker.transform.GetChild(0).gameObject;
            if(Mathf.Abs(BoundsOf(flag).size.y-.875f)>.001f)throw new Exception("Flag height changed");
            var group=marker.transform.GetChild(1);
            if(group.childCount!=4)throw new Exception("Expected four characters");
            int left=0,right=0;
            for(int i=0;i<group.childCount;i++)
            {
                var character=group.GetChild(i);var bounds=BoundsOf(character.gameObject);
                if(Mathf.Abs(bounds.size.y-CharacterHeight*SizeMultipliers[i])>.001f || Mathf.Abs(bounds.min.y-expected.y)>.001f)
                    throw new Exception("Character feet/reference height incorrect: "+character.name+" height="+bounds.size.y+" bottom="+bounds.min.y+" expected="+expected.y);
                if(character.name!=Names[i])throw new Exception("Unexpected character order: "+character.name);
                if(character.localPosition.x<0)left++;else right++;
                foreach(var r in character.GetComponentsInChildren<Renderer>())foreach(var mat in r.sharedMaterials)
                    if(mat==null || ShaderUtil.ShaderHasError(mat.shader))throw new Exception("Invalid character material");
            }
            if(left!=2 || right!=2)throw new Exception("Expected two characters per side");
            if(marker.GetComponentsInChildren<Collider>(true).Length!=0 || marker.GetComponentsInChildren<Rigidbody>(true).Length!=0)
                throw new Exception("Decorations must not add physics");
            var animators=group.GetComponentsInChildren<Animator>();
            if(animators.Length!=4)throw new Exception("Expected four idle animators");
            foreach(var animator in animators)
            {
                var clips=animator.runtimeAnimatorController.animationClips;
                if(clips.Length!=1 || Mathf.Abs(clips[0].length-3)>.001f || Mathf.Abs(clips[0].frameRate-30)>.001f || !clips[0].isLooping || animator.applyRootMotion)
                    throw new Exception("Expected original looping 3s/30fps idle without root motion");
            }
            Debug.Log("SUMMIT_CHARACTERS_PASS 4 animated characters / individual reference heights / feet aligned / 2 per side / flag unchanged / 3s 30fps loop / no physics");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        var preview=new PreviewRenderUtility();
        try
        {
            var stage=new GameObject("Summit preview");
            var model=SuperVision.ExperimentalClimb.SummitFlagMarker.Place(stage.transform,stage.transform);
            model.transform.localPosition=Vector3.zero;
            preview.AddSingleGO(stage);var bounds=BoundsOf(model);
            preview.camera.transform.position=bounds.center+new Vector3(.15f,.22f,-2.5f);
            preview.camera.transform.LookAt(bounds.center);preview.camera.fieldOfView=32;
            preview.camera.nearClipPlane=.01f;preview.camera.farClipPlane=20;
            preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.18f,.22f,.24f);
            preview.lights[0].intensity=1.2f;preview.lights[0].transform.rotation=Quaternion.Euler(35,-30,0);
            preview.lights[1].intensity=.6f;preview.ambientColor=Color.gray;
            preview.BeginStaticPreview(new Rect(0,0,1200,900));preview.Render(true);
            var image=preview.EndStaticPreview();File.WriteAllBytes("/private/tmp/summit-characters-preview.png",image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);
        }
        finally{preview.Cleanup();}
    }

}
#endif
