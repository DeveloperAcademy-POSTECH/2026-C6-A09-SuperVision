#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class RockPlatformChecks
{
    [MenuItem("Tools/SuperVision/Environment/Verify Diorama Rock Composition")]
    public static void Run()
    {
        var preview=new PreviewRenderUtility();
        try {
            var root=new GameObject("Isolated composition check");preview.AddSingleGO(root);
            var map=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("DioramaMinimap"),root.transform);
            var rs=map.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;
            foreach(var r in rs)b.Encapsulate(r.bounds);
            float scale=SuperVision.MountainMinimap.MountainMapSceneView.ModelScale*1.30f;
            map.transform.localScale=Vector3.one*scale;
            map.transform.localPosition=-new Vector3(b.center.x,b.min.y,b.center.z)*scale+Vector3.up*.006f;
            var platform=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("DioramaRockPlatform"),root.transform);
            float width=Mathf.Max(.4f,new Vector2(b.size.x,b.size.z).magnitude*scale*1.18f);
            platform.transform.localScale=Vector3.one*width;
            var ps=platform.GetComponentsInChildren<Renderer>();var pb=ps[0].bounds;foreach(var r in ps)pb.Encapsulate(r.bounds);
            if(Mathf.Abs(pb.max.y)>.001f)throw new Exception("Platform top is not at its origin");
            var mat=ps[0].sharedMaterial;
            if(mat.GetTexture("_BaseMap")==null||mat.GetTexture("_BumpMap")==null||!mat.IsKeywordEnabled("_NORMALMAP"))throw new Exception("Platform texture mapping missing");
            float height=b.size.y*scale;
            preview.camera.transform.position=new Vector3(width*1.5f,height+width*1.9f,-width*3.4f);
            preview.camera.transform.LookAt(new Vector3(0,height*.25f,0));
            preview.camera.fieldOfView=48;
            preview.camera.nearClipPlane=.01f;preview.camera.farClipPlane=20;
            preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.19f,.23f,.21f);
            preview.lights[0].intensity=2.5f;preview.lights[0].transform.rotation=Quaternion.Euler(50,-30,0);
            preview.lights[1].intensity=1.3f;preview.ambientColor=Color.gray;
            preview.BeginPreview(new Rect(0,0,1200,900),GUIStyle.none);preview.Render(true);
            var rt=(RenderTexture)preview.EndPreview();var prior=RenderTexture.active;RenderTexture.active=rt;
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();RenderTexture.active=prior;
            File.WriteAllBytes("/private/tmp/diorama-rock-composition.png",image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("ROCK_COMPOSITION_PASS top alignment, base/normal textures, existing diorama; capture=/private/tmp/diorama-rock-composition.png");
        } finally {preview.Cleanup();}
    }
}
#endif
