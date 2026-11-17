#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
[InitializeOnLoad] public static class TutorialCharacterRevealChecks {
 const string Key="DYNO.Character244.RevealCheck";static DevelopmentCourseController controller;static double deadline;static bool grew,revealed;
 static TutorialCharacterRevealChecks(){EditorApplication.update+=Tick;}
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
 var run=controller.courseView.ClimbRun;
 var traverse=run!=null?run.GetComponent<DemoRopeTraverse>():null;
 if(traverse!=null && intro!=null) {
 var marker=(GameObject)typeof(DemoRopeTraverse).GetField("checkpointMarker",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(traverse);
 if(intro.CurrentStage==DioramaEntrySequence.Stage.Growing)grew=true;
 bool afterGrowth=intro.CurrentStage==DioramaEntrySequence.Stage.Revealing || intro.CurrentStage==DioramaEntrySequence.Stage.Finished;
 if(afterGrowth){revealed=true;if(marker==null)throw new System.Exception("Character must exist after rock growth");var id=marker.GetInstanceID();traverse.ShowCheckpointCharacter();var again=(GameObject)typeof(DemoRopeTraverse).GetField("checkpointMarker",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(traverse);if(again.GetInstanceID()!=id)throw new System.Exception("Duplicate character");}
 else if(marker!=null)throw new System.Exception("Character spawned before rock finished rising");
 }
 if(controller.CurrentPhase!=DevelopmentCourseController.Phase.Playing)return;
 if(!grew || !revealed)throw new System.Exception("Growth/reveal phases were not observed");
 Debug.Log("TUTORIAL_CHARACTER244_REVEAL_PASS absent throughout growth, created after handoff, no duplicate, reaches gameplay");SessionState.EraseBool(Key);EditorApplication.Exit(0);
 }catch(System.Exception e){Debug.LogException(e);SessionState.EraseBool(Key);EditorApplication.Exit(1);}}
}
#endif
