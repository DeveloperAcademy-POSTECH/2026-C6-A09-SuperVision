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
 var view=controller.courseView;var hold=view.ClimbRun.Holds[0];
 var feedback=hold.GetComponent<SuperVision.Climbing.HoldFeedbackController>();
 var field=feedback.GetType().GetField("visualRoot",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
 var visual=(Transform)field.GetValue(feedback);var rootPosition=hold.transform.position;var rootScale=hold.transform.localScale;
 view.SetHoldReveal(1);float full=visual.localScale.magnitude;
 view.SetHoldReveal(.12f);float small=visual.localScale.magnitude;
 feedback.GetType().GetMethod("LateUpdate",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(feedback,null);
 if(small>=full*.8f || visual.localScale.magnitude>=full*.8f)throw new System.Exception("Hold model must grow visibly and survive feedback update");
 if(hold.transform.position!=rootPosition || hold.transform.localScale!=rootScale)throw new System.Exception("Growth must not move or scale hold contact root");
 view.SetHoldReveal(1);
 if(Mathf.Abs(visual.localScale.magnitude-full)>.00001f)throw new System.Exception("Hold must recover full presentation size");
 Debug.Log("HOLD_GROWTH_PASS visual growth, feedback update, fixed contact root, final size");
 AuthoredRockChecks.Verify(controller.courseView);
 // The tutorial comparison must never change the floating-stone material.
 var library=typeof(FloatingDemoCourse).Assembly.GetType("SuperVision.ExperimentalClimb.FloatingRockLibrary");
 void Tiling(int n)=>library.GetMethod("SetTextureTiling").Invoke(null,new object[]{n});
 Tiling(2);
 var other=view.ClimbRun.GetComponent<DemoRopeTraverse>().MainRun.MovingRoot.GetComponent<Renderer>();
 var stoneBlock=new MaterialPropertyBlock();other.GetPropertyBlock(stoneBlock);
 if(stoneBlock.GetFloat("_TextureTiling")!=1)throw new System.Exception("Floating stone must retain original 1x scale");
 var fresh=new GameObject("new stone scale check").AddComponent<MeshRenderer>();library.GetMethod("ApplyStone").Invoke(null,new object[]{fresh});fresh.GetPropertyBlock(stoneBlock);
 if(stoneBlock.GetFloat("_TextureTiling")!=1)throw new System.Exception("New floating stones must inherit original scale");
 Object.Destroy(fresh.gameObject);Tiling(4);
 var original=Resources.Load<Mesh>("FloatingRocks/Tutorial");var actual=controller.courseView.Backdrop.SurfaceMesh;
 if(actual.bounds.size.x>original.bounds.size.x-2+.001f || Mathf.Abs(actual.bounds.center.x)>.03f)throw new System.Exception("Shaped rock must fit trimmed width and center on route");
 if(Mathf.Abs(original.bounds.max.z-actual.bounds.max.z-1.5f)>.001f)throw new System.Exception("Back must be trimmed by exactly 1.5 metres");
 Debug.Log("TUTORIAL_BACK_AND_SCALE_PASS back="+actual.bounds.max.z+" floating=1 tutorial=4");
 Debug.Log("TUTORIAL_SURFACE_CHECK_PASS long="+System.Environment.GetEnvironmentVariable("TEXTURE_LONG")+" width="+actual.bounds.size.x+" raycast support and summit landing unchanged");SessionState.EraseBool(Key);EditorApplication.Exit(0);
 }catch(System.Exception e){Debug.LogException(e);SessionState.EraseBool(Key);EditorApplication.Exit(1);}}
}
#endif
