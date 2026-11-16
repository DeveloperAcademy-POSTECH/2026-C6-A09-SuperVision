#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
[InitializeOnLoad] public static class TutorialSurfaceChecks {
 const string Key="DYNO.Texture216.SurfaceCheck";static DevelopmentCourseController controller;static double deadline;
 static TutorialSurfaceChecks(){EditorApplication.update+=Tick;}
 public static void Run(){
 DioramaPedestalChecks.Run();
 EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
 var cam=new GameObject("Test head").AddComponent<Camera>();cam.tag="MainCamera";cam.transform.SetPositionAndRotation(new Vector3(1,1.4f,-2),Quaternion.Euler(0,25,0));cam.gameObject.AddComponent<AudioListener>();cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
 var root=new GameObject("Surface fixture");var view=root.AddComponent<PlaceholderCourseView>();view.material=AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");view.holdPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");GloveEditorAssets.Configure(view);root.AddComponent<DevelopmentCourseController>().courseView=view;
 SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;
 }
 static void Tick(){if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying)return;try {
 double now=Time.realtimeSinceStartupAsDouble;
 if(controller==null){controller=Object.FindFirstObjectByType<DevelopmentCourseController>();if(controller==null)return;controller.HandleCommand(System.Environment.GetEnvironmentVariable("TEXTURE_LONG")=="1"?15:12);deadline=now+100;}
 if(now>deadline)throw new System.Exception("Surface test startup timeout");
 if(controller.EntrySequence!=null&&controller.EntrySequence.CurrentStage==DioramaEntrySequence.Stage.WaitingForTouch){var p=controller.courseView.ClimbRun.transform.InverseTransformPoint(controller.EntrySequence.TouchPoint);controller.courseView.ClimbRun.SetSimulatedHands(new ClimbHandFrame{tracked=true,sourceTime=now,wrist=p,contact=p,measurementPalm=p,measurementPalmKnown=true},default);}
 var intro=controller.EntrySequence;
 if(intro!=null && intro.RockVisual!=null){
 if(intro.RockVisual.GetComponent<MeshFilter>().sharedMesh!=controller.courseView.Backdrop.SurfaceMesh)throw new System.Exception("Intro must use the newly trimmed gameplay mesh");
 var block=new MaterialPropertyBlock();intro.RockVisual.GetComponent<Renderer>().GetPropertyBlock(block);
 if(block.GetFloat("_RockUVTiling")!=4)throw new System.Exception("Intro must inherit 4x texture setting");
 }
 if(controller.CurrentPhase!=DevelopmentCourseController.Phase.Playing)return;
 AuthoredRockChecks.Verify(controller.courseView);
 var original=Resources.Load<Mesh>("FloatingRocks/Tutorial");var actual=controller.courseView.Backdrop.SurfaceMesh;
 if(Mathf.Abs(original.bounds.size.x-actual.bounds.size.x-1)>.001f)throw new System.Exception("Width must reduce by exactly 1m");
 Debug.Log("TUTORIAL_SURFACE_CHECK_PASS long="+System.Environment.GetEnvironmentVariable("TEXTURE_LONG")+" width="+actual.bounds.size.x+" raycast support and summit landing unchanged");SessionState.EraseBool(Key);EditorApplication.Exit(0);
 }catch(System.Exception e){Debug.LogException(e);SessionState.EraseBool(Key);EditorApplication.Exit(1);}}
}
#endif
