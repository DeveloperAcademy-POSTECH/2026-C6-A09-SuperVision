#if UNITY_EDITOR
using System;
using System.IO;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
public static class SummitFlagAssetSetup
{
    const string Folder="Assets/Art/SummitFlag/", Prefab="Assets/Resources/SummitFlag.prefab";
    [MenuItem("Tools/SuperVision/Bake summit flag")]
    public static void Bake()
    {
        var shader=Shader.Find("Universal Render Pipeline/Lit");
        if(shader==null)throw new Exception("URP Lit shader missing");
        string sourcePath=Folder+"SummitFlag_Combined.fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(sourcePath);
        var takes=importer.defaultClipAnimations;
        if(takes.Length!=1)throw new Exception("Expected one supplied summit flag take");
        // Replay the original 30fps/3s rig animation without changing its curves.
        takes[0].loopTime=true;importer.clipAnimations=takes;importer.importAnimation=true;importer.SaveAndReimport();
        AnimationClip idle=null;
        foreach(var asset in AssetDatabase.LoadAllAssetsAtPath(sourcePath))
            if(asset is AnimationClip clip && !clip.name.StartsWith("__preview__")){idle=clip;break;}
        if(idle==null)throw new Exception("Supplied summit flag animation missing");
        const string controllerPath="Assets/Art/SummitFlag/SummitFlag.controller";
        var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if(controller==null)controller=AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        var machine=controller.layers[0].stateMachine;
        var state=machine.states.Length==0?machine.AddState("Flag loop"):machine.states[0].state;
        state.motion=idle;state.speed=1;machine.defaultState=state;EditorUtility.SetDirty(controller);
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
        if(source==null)throw new Exception("Supplied summit flag model missing");
        var root=new GameObject("SummitFlag");
        try
        {
            var model=UnityEngine.Object.Instantiate(source,root.transform,false);
            // The supplied cloth front faces +Z. Turn it toward the approaching player
            // so GOAL is readable from the course, rather than its mirrored back face.
            model.transform.Rotate(Vector3.up,180,Space.World);
            var renderers=model.GetComponentsInChildren<Renderer>();
            if(renderers.Length==0)throw new Exception("Flag has no renderers");
            Bounds bounds=renderers[0].bounds,rocks=default;bool foundRocks=false;
            foreach(var r in renderers)
            {
                bounds.Encapsulate(r.bounds);
                if(r.name.Contains("Rocks")){rocks=r.bounds;foundRocks=true;}
                var slots=r.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                {
                    string name=slots[i]!=null?slots[i].name:"";
                    string texture=name.Contains("Fabric")?"SummitFlag_BaseColor":name.Contains("Pole")?"SummitPole_BaseColor":name.Contains("Stone")?"SummitRocks_BaseColor":null;
                    if(texture==null)throw new Exception("Unknown supplied flag material: "+name);
                    string materialPath=Folder+texture+".mat";
                    var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                    if(material==null){material=new Material(shader);AssetDatabase.CreateAsset(material,materialPath);}
                    var colour=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+texture+".png");
                    if(colour==null)throw new Exception("Missing supplied colour texture: "+texture);
                    material.SetTexture("_BaseMap",colour);material.SetColor("_BaseColor",Color.white);material.SetFloat("_Smoothness",.2f);
                    // Cloth is visible from either side; solid pole/rocks retain back-face culling.
                    material.SetFloat("_Cull",name.Contains("Fabric")?0:2);
                    EditorUtility.SetDirty(material);slots[i]=material;
                }
                r.sharedMaterials=slots;
            }
            if(!foundRocks || bounds.size.y<.001f)throw new Exception("Invalid flag base/height");
            // Keep the pole/base over the old post position; preserve the model's proportions.
            model.transform.localPosition-=new Vector3(rocks.center.x,bounds.min.y,rocks.center.z);
            model.transform.localPosition/=bounds.size.y;model.transform.localScale/=bounds.size.y;
            var animator=model.GetComponent<Animator>();if(animator==null)animator=model.AddComponent<Animator>();
            animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            foreach(var c in model.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
            foreach(var body in model.GetComponentsInChildren<Rigidbody>(true))UnityEngine.Object.DestroyImmediate(body);
            PrefabUtility.SaveAsPrefabAsset(root,Prefab);AssetDatabase.SaveAssets();
            Debug.Log("SUMMIT_FLAG_BAKED normalizedHeight=1m runtimeHeight="+SummitFlagMarker.Height+" no colliders");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    static Bounds BoundsOf(GameObject value)
    {
        var renderers=value.GetComponentsInChildren<Renderer>();
        var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);return bounds;
    }
    [MenuItem("Tools/SuperVision/Verify and preview summit flag")]
    public static void VerifyAndPreview()
    {
        var root=new GameObject("Summit flag fixture");
        try
        {
            root.transform.SetPositionAndRotation(new Vector3(1,2,3),Quaternion.Euler(0,35,0));
            var marker=SummitFlagMarker.Place(root.transform,root.transform);
            var flag=marker.transform.GetChild(0).gameObject;
            var bounds=BoundsOf(flag);var expected=root.transform.TransformPoint(SummitFlagMarker.BaseInCourse);
            if(Vector3.Distance(marker.transform.position,expected)>.0001f || Mathf.Abs(bounds.min.y-expected.y)>.0001f || Mathf.Abs(bounds.size.y-.875f)>.001f)
                throw new Exception("Flag must retain the old post's base and 87.5cm height");
            if(marker.GetComponentsInChildren<Collider>(true).Length!=0 || marker.GetComponentsInChildren<Rigidbody>(true).Length!=0)
                throw new Exception("Flag must remain decorative");
            foreach(var r in flag.GetComponentsInChildren<Renderer>())foreach(var mat in r.sharedMaterials)
                if(mat.mainTexture==null || ShaderUtil.ShaderHasError(mat.shader))throw new Exception("Flag material/texture not ready");
            var animator=flag.GetComponentInChildren<Animator>();
            if(animator==null || animator.runtimeAnimatorController==null || animator.applyRootMotion)throw new Exception("Flag animator not connected");
            var clips=animator.runtimeAnimatorController.animationClips;
            if(clips.Length!=1 || !clips[0].isLooping || Mathf.Abs(clips[0].length-3)>.001f || Mathf.Abs(clips[0].frameRate-30)>.001f)
                throw new Exception("Expected original looping flag animation (3s/30fps)");
            Debug.Log("SUMMIT_FLAG_PASS base alignment/87.5cm height/proportional scale/three materials/no physics/3s 30fps animation loop");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        var preview=new PreviewRenderUtility();
        try
        {
            var model=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SummitFlag"));model.transform.localScale=Vector3.one*SummitFlagMarker.Height;
            preview.AddSingleGO(model);var bounds=BoundsOf(model);
            preview.camera.transform.position=bounds.center+new Vector3(1,.35f,-2).normalized*bounds.size.magnitude*1.9f;
            preview.camera.transform.LookAt(bounds.center);preview.camera.fieldOfView=32;preview.camera.nearClipPlane=.01f;preview.camera.farClipPlane=20;
            preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.18f,.22f,.24f);
            preview.lights[0].intensity=1.2f;preview.lights[0].transform.rotation=Quaternion.Euler(35,-30,0);
            preview.lights[1].intensity=.6f;preview.ambientColor=Color.gray;
            preview.BeginStaticPreview(new Rect(0,0,800,900));preview.Render(true);
            var image=preview.EndStaticPreview();File.WriteAllBytes("/private/tmp/summit-flag-preview.png",image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);
        }
        finally{preview.Cleanup();}
    }
}
#endif
