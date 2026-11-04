#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using SuperVision.MountainMinimap;
public static class MinimapHeadRenderChecks {
 public static void Run() {
  try {
   MinimapSurfaceBake.Bake();DioramaMinimapChecks.Verify();MinimapHeadFocusChecks.Verify();
   var directory=Environment.GetEnvironmentVariable("DYNO_MINIMAP_SCREENSHOTS");Directory.CreateDirectory(directory);
   var camera=new GameObject("Minimap verification camera").AddComponent<Camera>();camera.tag="MainCamera";
   camera.nearClipPlane=.01f;camera.farClipPlane=100;camera.fieldOfView=42;
   camera.backgroundColor=new Color(.18f,.25f,.29f);camera.clearFlags=CameraClearFlags.SolidColor;
   var light=new GameObject("Verification light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.3f;light.transform.rotation=Quaternion.Euler(35,-30,0);
   RenderSettings.ambientLight=new Color(.7f,.7f,.7f);
   var view=new GameObject("Minimap actual view").AddComponent<MountainMapSceneView>();
   view.Initialize(Pose.identity,1,new Material(Shader.Find("Universal Render Pipeline/Lit")));
   var initial=view.transform.rotation;
   var towardHead=-view.transform.position;towardHead.y=0;
   if(Vector3.Angle(view.transform.forward,towardHead)>.01f)throw new Exception("Initial diorama must face the captured head");
   view.UpdateBillboard(Vector3.zero,.1f);
   if(Quaternion.Angle(initial,view.transform.rotation)>.01f)throw new Exception("Initial billboard drift");
   if(Mathf.Abs(view.transform.localScale.x-.105f)>.0001f || Mathf.Abs(view.transform.position.y+.25f)>.0001f)throw new Exception("Placement size/height mismatch");
   if(Vector3.Distance(view.transform.position,new Vector3(.29f,-.25f,.86f))>.0001f)throw new Exception("Placement left/depth mismatch");
   var moved=new GameObject("Rotated placement check").AddComponent<MountainMapSceneView>();
   var frame=new Pose(new Vector3(2,1.6f,-3),Quaternion.Euler(0,73,0));moved.Initialize(frame,1,new Material(Shader.Find("Universal Render Pipeline/Lit")));
   var expected=frame.position-moved.transform.position;expected.y=0;
   if(Vector3.Angle(moved.transform.forward,expected)>.01f)throw new Exception("Rotated frame does not face captured head");
   UnityEngine.Object.DestroyImmediate(moved.gameObject);
   Debug.Log("MINIMAP_PLACEMENT_CHECKS_PASSED initial facing; no initial drift; raised 20cm; scale 0.6; left 5cm; farther 10cm; rotated frame");
   var render=new RenderTexture(1280,960,24);camera.targetTexture=render;
   int n=0;
   foreach(float progress in new[]{0f,.25f,.5f,.75f,1f})foreach(float yaw in new[]{-30f,0f,30f}) {
    view.ShowProgress(progress);
    var target=view.transform.TransformPoint(new Vector3(-.3f,.85f,0));
    camera.transform.position=target+Quaternion.Euler(0,yaw,0)*Vector3.back*.7f;
    camera.transform.LookAt(target);
    for(int i=0;i<20;i++)view.UpdateHeadPose(new Pose(camera.transform.position,camera.transform.rotation),true,.05f);
    if(view.FocusAlpha<.99f)throw new Exception("Actual view failed to reveal for head pose");
    camera.Render();RenderTexture.active=render;var texture=new Texture2D(1280,960,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1280,960),0,0);texture.Apply();
    File.WriteAllBytes(System.IO.Path.Combine(directory,$"map-{n++:00}-{progress:0.00}-{yaw:0}.png"),texture.EncodeToPNG());UnityEngine.Object.DestroyImmediate(texture);
   }
   var away=new Pose(camera.transform.position,Quaternion.LookRotation(-camera.transform.forward));
   for(int i=0;i<20;i++)view.UpdateHeadPose(away,true,.05f);
   if(view.FocusAlpha>0)throw new Exception("Actual view did not hide after head turn");
   view.gameObject.SetActive(false);if(view.FocusAlpha>0)throw new Exception("Disable did not reset");
   Debug.Log("HEAD_RENDER_CHECKS_PASSED 15 progress/view combinations; head turn hide; disable reset");
   EditorApplication.Exit(0);
  }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
 }
}
#endif
