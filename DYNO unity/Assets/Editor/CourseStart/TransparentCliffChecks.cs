using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.ExperimentalClimb;
using SuperVision.CourseStart;

// Focused actual-mesh check; no mock successful course preparation/completion.
[InitializeOnLoad]
public static class TransparentCliffChecks
{
    const string Key="DYNO.TransparentCliffChecks";
    static ExperimentalClimbRun run;
    static GameObject root;
    static double began;
    static int stage;
    static TransparentCliffChecks(){if(SessionState.GetBool(Key,false))Attach();}
    static void Attach(){stage=0;began=EditorApplication.timeSinceStartup;EditorApplication.update+=Tick;}
    public static void Run(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;}
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    static ClimbBackdropView Build()
    {
        var cliff=new GameObject("Transparent cliff check").AddComponent<ClimbBackdropView>();
        cliff.transform.SetParent(root.transform,false);cliff.Configure(run,new CliffStyle(),false);cliff.SetReveal(1);
        return cliff;
    }
    static void Tick()
    {
        try {
            if(EditorApplication.timeSinceStartup-began>45)throw new Exception("Transparent cliff test timeout");
            if(!EditorApplication.isPlaying)return;
            if(stage==0) {
                root=new GameObject("Cliff113 fitted fixture");
                var view=root.AddComponent<PlaceholderCourseView>();
                Check(!view.showDevelopmentWall,"New course view defaults transparent");
                run=root.AddComponent<ExperimentalClimbRun>();
                run.Initialize(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab"),root.transform,new SeededClimbLayout(20261031));
                stage=1;return;
            }
            if(!run.VisualsFitted)return;
            var cliff=Build();
            Check(cliff.IsBuilt&&cliff.SurfaceMesh.vertexCount>0,"Actual fitted cliff mesh built");
            Check(cliff.Opacity==0&&!cliff.IsVisible&&cliff.OutlineOpacity>0,"First visible state is transparent with outlines");
            foreach(var hold in run.Holds)Check(hold.gameObject.activeInHierarchy,"Holds remain available");
            float height=run.Motor.Height;
            cliff.SetOpacity(.6f,true);Check(cliff.IsVisible&&cliff.Opacity==.6f,"Menu can show the cliff");
            run.SetPaused(true);run.SetPaused(false);Check(cliff.Opacity==.6f,"Resume preserves opacity");
            var next=Build();Check(next.IsBuilt&&!next.IsVisible&&next.Opacity==0,"New course visual starts transparent again");
            Check(run.Motor.Height==height,"Appearance never changes ascent");
            UnityEngine.Debug.Log("TRANSPARENT_CLIFF_113_PASSED actual fitted mesh / initial zero / holds / menu / pause-resume / new visual");
            Finish(0);
        }catch(Exception e){UnityEngine.Debug.LogException(e);Finish(1);}
    }
    static void Finish(int code){SessionState.EraseBool(Key);EditorApplication.update-=Tick;EditorApplication.Exit(code);}
}
