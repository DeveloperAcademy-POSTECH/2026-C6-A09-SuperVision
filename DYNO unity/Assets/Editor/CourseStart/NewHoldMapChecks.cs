using System;
using System.Linq;
using SuperVision.Climbing;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NewHoldMapChecks
{
    const string Key = "NewHoldMapChecks";
    static ExperimentalClimbRun run;
    static int phase, cross, previousFrame = -1;
    static double deadline;
    static NewHoldMapChecks() { if (SessionState.GetBool(Key,false)) Attach(); }
    static void Attach() { deadline=EditorApplication.timeSinceStartup+100; EditorApplication.update+=Tick; }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera=new GameObject("Camera").AddComponent<Camera>();
        camera.tag="MainCamera";
        camera.gameObject.AddComponent<AudioListener>();
        SessionState.SetBool(Key,true);
        Attach();
        EditorApplication.isPlaying=true;
    }
    static ClimbHandFrame Frame(Vector3 point, double now, float drop=0) => new ClimbHandFrame {
        tracked=true, wristKnown=true, wrist=point-Vector3.up*drop,
        contact=point-Vector3.up*drop, sourceTime=now
    };
    static void Check(bool ok,string why) { if (!ok) throw new Exception(why); }
    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup>deadline) throw new Exception("Map hold test timeout phase "+phase);
            if (!EditorApplication.isPlaying || Time.frameCount == previousFrame) return;
            previousFrame = Time.frameCount;
            double now=Time.realtimeSinceStartupAsDouble;
            if (run==null)
            {
                var root=new GameObject("Map test");
                var moving=new GameObject("Moving").transform;
                moving.SetParent(root.transform,false);
                run=root.AddComponent<ExperimentalClimbRun>();
                run.Initialize(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab"),moving,new FloatingDemoCourse(mainCourse:true));
                return;
            }
            if (!run.VisualsFitted) return;
            if (phase==0)
            {
                var names=run.Holds.SelectMany(h=>h.GetComponentsInChildren<HoldModelVariant>()).Select(v=>v.name).Distinct().ToArray();
                Debug.Log("MAP_NEW_MODELS "+string.Join(",",names));
                Check(names.Any(n=>n!="Hold06_Cross"),"New basic models must appear in real map");
                cross=run.Holds.FindIndex(h=>h.IsCrossHold);
                Check(cross>=0,"Occasional cross must appear");
                Check(FloatingDemoCourse.HoldColor(-1)==new Color32(181,157,123,255),"Darker beige basic holds");
                run.SetPaused(false);
                phase=1;
            }
            run.SetPaused(true);
            var hold=run.Holds[cross];
            var contact=hold.GetComponent<OrientedHoldContact>();
            var point=run.transform.InverseTransformPoint(contact.transform.TransformPoint(contact.LocalBounds.center));
            for (int n=0;n<60;n++)
            {
                double time=10+n*.02;
                var hand=Frame(point,time,Mathf.Max(0,n-10)*.002f);
                run.Motor.Step(hand,default,time);
            }
            Check(run.Motor.Height>.03f,"Single hand cross climbing height="+run.Motor.Height);
            Debug.Log("CROSS_SINGLE_HAND_PASS height="+run.Motor.Height);
            run.Motor.ResumeFromLauncher(0);
            run.MovingRoot.localPosition=Vector3.zero;
            var jumps=run.GetComponent<CrossHoldJumps>();
            for (int n=0;n<220;n++)
            {
                double time=20+n*.02;
                float drop=n<120 ? 0 : Mathf.Min((n-120)*.016f,.24f);
                var hand=Frame(point,time,drop);
                jumps.Step(hand,hand,time,point.y+.15f,.02f);
            }
            Check(run.Motor.Height>.8f,"Two hands charge and jump must advance motor height="+run.Motor.Height);
            Check(run.Summit==null,"Cross cannot start summit top-out");
            Debug.Log("CROSS_TWO_HAND_JUMP_PASS height="+run.Motor.Height);
            Check(run.MovingRoot.localPosition.z==0,"No forward ledge landing");
            SessionState.EraseBool(Key);
            Debug.Log("NEW_HOLD_MAP_ALL_PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); SessionState.EraseBool(Key); EditorApplication.Exit(1); }
    }
}
