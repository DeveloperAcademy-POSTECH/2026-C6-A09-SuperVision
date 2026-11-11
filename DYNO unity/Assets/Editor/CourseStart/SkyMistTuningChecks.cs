#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using SuperVision.CourseStart;
public static class SkyMistTuningChecks {
 [MenuItem("Tools/SuperVision/Environment/Verify Mist Rendering And Defaults")]
 static void Run() {
  var p=new PreviewRenderUtility();Material m=null;Mesh mesh=null;GameObject envRoot=null;
  var type=typeof(ForestClimbEnvironment);var flags=BindingFlags.Instance|BindingFlags.NonPublic;
  var materialField=type.GetField("panoramaMaterial",flags);
  try {
   var shader=Resources.Load<Shader>("ForestPanoramaFade");m=new Material(shader);
   if(m.GetFloat("_LowerSkyFogTopDegrees")!=-60 || m.GetFloat("_LowerSkyFogOpacity")!=0)throw new Exception("Shader defaults differ");
   envRoot=new GameObject("Inactive tuning bridge test");envRoot.SetActive(false);
   var env=envRoot.AddComponent<ForestClimbEnvironment>();materialField.SetValue(env,m);
   var apply=type.GetMethod("ApplySkyMistSettings",flags);
   mesh=(Mesh)type.GetMethod("CreatePanoramaMesh",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
   var go=new GameObject("Actual sky shader render check");p.AddSingleGO(go);go.transform.localScale=Vector3.one*80;
   go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=m;
   m.SetFloat("_Reveal",1);m.SetFloat("_SkyAscent",1);
   var source=AssetDatabase.LoadAssetAtPath<Material>("Assets/Environment360/M_PureSky_4k.mat");
   m.SetTexture("_SkyTex",source.GetTexture("_MainTex"));m.SetFloat("_HasSkyPanorama",1);
   m.SetColor("_SkyTint",source.GetColor("_Tint"));m.SetFloat("_SkyExposure",source.GetFloat("_Exposure"));
   p.camera.transform.position=Vector3.zero;p.camera.transform.rotation=Quaternion.Euler(45,0,0);
   p.camera.fieldOfView=75;p.camera.nearClipPlane=.01f;p.camera.farClipPlane=200;p.camera.clearFlags=CameraClearFlags.SolidColor;
   Color Capture(float angle,float opacity,string file) {
    apply.Invoke(env,new object[]{angle,opacity});
    if(Mathf.Abs(m.GetFloat("_LowerSkyFogTopDegrees")-angle)>.001 || Mathf.Abs(m.GetFloat("_LowerSkyFogOpacity")-opacity)>.001)throw new Exception("C# material values not applied");
    p.BeginPreview(new Rect(0,0,800,450),GUIStyle.none);p.Render(true);var rt=(RenderTexture)p.EndPreview();
    var old=RenderTexture.active;RenderTexture.active=rt;
    var img=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);img.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);img.Apply();RenderTexture.active=old;
    var center=img.GetPixel(rt.width/2,rt.height/2);
    if(QualitySettings.activeColorSpace==ColorSpace.Linear && !rt.sRGB){var colors=img.GetPixels();for(int k=0;k<colors.Length;k++)colors[k]=colors[k].gamma;img.SetPixels(colors);img.Apply();}
    File.WriteAllBytes("/private/tmp/mist-audit-"+file+".png",img.EncodeToPNG());UnityEngine.Object.DestroyImmediate(img);return center;
   }
   var clear=Capture(-60,0,"clear");

   var fog=Capture(5,1,"fog");
   var zero=Capture(5,0,"zero");
   var low=Capture(-60,1,"low-edge");
   float Difference(Color a,Color b)=>Mathf.Max(Mathf.Abs(a.r-b.r),Mathf.Abs(a.g-b.g),Mathf.Abs(a.b-b.b));
   if(Difference(clear,fog)<.1f)throw new Exception("Opacity does not visibly change rendered pixels");
   if(Difference(clear,zero)>.005f)throw new Exception("Zero opacity still changes sky");
   if(Difference(clear,low)>.005f)throw new Exception("Lowered angle still covers eye direction");
   var preview=type.GetMethod("MistPreviewAscent",BindingFlags.Static|BindingFlags.NonPublic);
   if((float)preview.Invoke(null,new object[]{.25f,true})!=1 || (float)preview.Invoke(null,new object[]{.25f,false})!=.25f)throw new Exception("Pause preview/resume differs");
   if(ShaderUtil.ShaderHasError(shader))throw new Exception("Shader failed to compile");
   Debug.Log("MIST_RENDER_AUDIT_PASS actual rendered opacity difference="+Difference(clear,fog)+"; original EXR sky source; zero has no mist; angle -60 clear; defaults -60/0; pause/resume intact.");
  } finally {if(envRoot!=null){materialField.SetValue(envRoot.GetComponent<ForestClimbEnvironment>(),null);UnityEngine.Object.DestroyImmediate(envRoot);}p.Cleanup();if(m!=null)UnityEngine.Object.DestroyImmediate(m);if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh);}
 }
}
#endif
