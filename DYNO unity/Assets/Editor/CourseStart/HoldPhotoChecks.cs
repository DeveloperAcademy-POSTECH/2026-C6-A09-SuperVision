using System;
using System.IO;
using System.Reflection;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class HoldPhotoChecks
{
    const string Key="HoldPhotoChecks";
    static ExperimentalClimbRun lower,tutorial;
    static DemoRopeTraverse rope;
    static int phase;
    static double deadline;
    static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static string Output => Path.GetFullPath(Environment.GetEnvironmentVariable("DYNO_HOLD_PHOTO_OUTPUT") ?? "../../output/new-holds-20261116/photo-feedback");
    static HoldPhotoChecks(){if(SessionState.GetBool(Key,false))Attach();}
    static void Attach(){deadline=EditorApplication.timeSinceStartup+120;EditorApplication.update+=Tick;}
    public static void Run(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);var camera=new GameObject("Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();camera.backgroundColor=new Color(.17f,.22f,.28f);camera.clearFlags=CameraClearFlags.SolidColor;var light=new GameObject("Light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.transform.rotation=Quaternion.Euler(25,-20,0);RenderSettings.ambientLight=Color.gray;SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;}
    static ExperimentalClimbRun Build(bool main,float x)
    {
        var root=new GameObject(main?"Lower":"Tutorial");root.transform.position=Vector3.right*x;
        var moving=new GameObject("Moving").transform;moving.SetParent(root.transform,false);
        var route=new FloatingDemoCourse(mainCourse:main);
        var run=root.AddComponent<ExperimentalClimbRun>();run.Initialize(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab"),moving,route);
        var wall=moving.gameObject.AddComponent<ClimbBackdropView>();
        if(main){moving.gameObject.AddComponent<MeshFilter>().sharedMesh=route.BuildIslands(route.GoalHeight+.33f);var renderer=moving.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=new Material(Resources.Load<Shader>("CliffSurface"));renderer.sharedMaterial.SetTexture("_BaseMap",Resources.Load<Texture2D>("FloatingRocks/Stone"));renderer.sharedMaterial.SetFloat("_TerrainColors",1);renderer.sharedMaterial.SetFloat("_Reveal",1.1f);renderer.sharedMaterial.SetFloat("_Opacity",1);wall.BuildStageHolds(route,route.GoalHeight+.33f);}
        else{wall.Demo=DemoTerrain.Islands;wall.Configure(run,new CliffStyle(),true);}
        run.EnableSummit(wall);return run;
    }
    static void Capture(string name,Vector3 center,float size)
    {
        var camera=Camera.main;camera.transform.SetPositionAndRotation(center-Vector3.forward*1.5f,Quaternion.identity);camera.orthographic=true;camera.orthographicSize=size;
        var rt=new RenderTexture(1200,1000,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;var tex=new Texture2D(1200,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1200,1000),0,0);tex.Apply();Directory.CreateDirectory(Output);File.WriteAllBytes(Path.Combine(Output,name+".png"),tex.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.Destroy(tex);rt.Release();UnityEngine.Object.Destroy(rt);
    }
    static void Check(bool valid,string message){if(!valid)throw new Exception(message);}
    static void CheckSummitCharge(ExperimentalClimbRun run,string name)
    {
        var wall=run.Wall;var hold=wall.SummitHold;
        var left=run.transform.InverseTransformPoint(hold.FrontPoint(.2f));
        var right=run.transform.InverseTransformPoint(hold.FrontPoint(.8f));
        var settings=new ClimbPrototypeSettings();
        var action=new SummitTopOut(left,right,Vector3.zero,settings,new PrototypeGripProvider(settings));
        action.JumpEnabled=true;
        action.HeadHeight=Mathf.Min(left.y,right.y)+.1f;
        action.SurfaceDistance=p=>hold.Distance(run.transform.TransformPoint(p));
        for(int n=0;n<100;n++) {
            double now=100+n*.02;
            action.Step(new ClimbHandFrame{tracked=true,wristKnown=true,wrist=left,contact=left,sourceTime=now},
                new ClimbHandFrame{tracked=true,wristKnown=true,wrist=right,contact=right,sourceTime=now},now,.02f);
        }
        Check(action.GaugeVisible && action.ChargeSeconds>=SummitTopOut.FullCharge,"Summit must fully charge "+name);
        wall.ShowCharge(action,hold);
        var gauge=(Transform)typeof(ClimbBackdropView).GetField("gauge",Private).GetValue(wall);
        Check(gauge!=null && gauge.gameObject.activeInHierarchy,"Charged summit has no visible gauge "+name);
        Check(Mathf.Abs(gauge.GetComponent<Renderer>().sharedMaterial.GetFloat("_Charge")-action.ChargeSeconds)<.001f,
            "Summit gauge charge mismatch "+name);
        Capture(name,hold.transform.position+wall.transform.up*.08f,.25f);
        wall.ShowCharge(null,null);
        Check(!gauge.gameObject.activeSelf,"Summit gauge remains after charge is cleared "+name);
        wall.ShowCharge(action,hold);
        Check(gauge==(Transform)typeof(ClimbBackdropView).GetField("gauge",Private).GetValue(wall),"Repeated charge duplicates gauge");
        action.Suspend();wall.ShowCharge(action,hold);
        Check(!gauge.gameObject.activeSelf,"Suspended summit gauge remains visible");
        Debug.Log("SUMMIT_CHARGE_GAUGE_PASS "+name);
    }
    static void Tick()
    {
        try{
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Photo check timeout "+phase);
            if(!EditorApplication.isPlaying)return;
            if(phase==0){lower=Build(true,-4);tutorial=Build(false,4);phase++;return;}
            if(!lower.VisualsFitted || !tutorial.VisualsFitted || !tutorial.Wall.IsBuilt)return;
            if(phase==1){lower.PrepareRopeTraverse();rope=lower.GetComponent<DemoRopeTraverse>();var destination=(Transform)typeof(DemoRopeTraverse).GetField("destination",Private).GetValue(rope);destination.gameObject.SetActive(true);rope.MainRun.gameObject.SetActive(true);rope.StoneRun.gameObject.SetActive(true);typeof(DemoRopeTraverse).GetMethod("SetDestinationOpacity",Private).Invoke(rope,new object[]{1f});typeof(DemoRopeTraverse).GetMethod("SetDestinationHoldGrowth",Private).Invoke(rope,new object[]{1f});tutorial.PrepareRopeTraverse();lower.MovingRoot.GetComponent<Renderer>().forceRenderingOff=true;foreach(var h in lower.Holds)foreach(var r in h.GetComponentsInChildren<Renderer>())r.forceRenderingOff=true;lower.Wall.SetLongHoldReveal(0);phase++;return;}
            if(!rope.MainRun.VisualsFitted || !rope.StoneRun.VisualsFitted)return;
            Check(lower.Wall.TutorialHold==null,"Redundant main jump bar remains");
            foreach(var stage in new[]{lower,rope.MainRun}) {
                Check(stage.IsHoldAvailable(0),"Rope arrival grip must be available");
                var grip=stage.Holds[0].GetComponent<OrientedHoldContact>();
                var point=stage.transform.InverseTransformPoint(grip.transform.TransformPoint(grip.LocalBounds.center));
                Check(point.x<-.10f && point.y>.10f,"Arrival grip must clear the rope ring above/left");
                Check(stage.AcceptsHand(0,0) && stage.AcceptsHand(0,1),"Arrival grip must accept either hand");
                Check(stage.Distance(0,point)<.025f,"Arrival grip contact must follow the visible model");
            }
            Check(lower.Holds[5].IsCrossHold,"Right hand route grip must be a cross");
            var top=rope.StoneRun.Holds[2].GetComponent<OrientedHoldContact>();
            var edge=top.LocalBounds.center;edge.x=top.LocalBounds.max.x;
            Check(rope.StoneRun.transform.InverseTransformPoint(top.transform.TransformPoint(edge)).x<-.075f,"Departure grip overlaps rope column");
            foreach(var hold in rope.StoneRun.Holds)Debug.Log("PHOTO_DEPARTURE "+hold.HoldId+" model="+hold.GetComponentInChildren<SuperVision.Climbing.HoldModelVariant>()?.name+" point="+hold.transform.position);
            Capture("departure",new Vector3(-4,.70f,.45f),.46f);Capture("arrival",rope.MainRun.transform.TransformPoint(new Vector3(0,.04f,.45f)),.40f);
            tutorial.Wall.SetVisible(true);tutorial.Wall.SetReveal(1);
            var hint=tutorial.GetComponent<TutorialHoldHints>();typeof(TutorialHoldHints).GetMethod("ShowLesson",Private).Invoke(hint,new object[]{3,false});var panel=(Transform)typeof(TutorialHoldHints).GetField("panel",Private).GetValue(hint);panel.gameObject.SetActive(true);panel.localScale=Vector3.one;
            foreach(int lesson in new[]{4,5,3}) {
                typeof(TutorialHoldHints).GetMethod("ShowLesson",Private).Invoke(hint,new object[]{lesson,false});
                Check(panel.GetComponent<MeshFilter>().sharedMesh.vertexCount>4,"Missing rock backing for lesson "+lesson);
                Capture("tutorial-rock-"+lesson,panel.TransformPoint(panel.GetComponent<MeshFilter>().sharedMesh.bounds.center),.22f);
            }
            var panelBounds=panel.GetComponent<Renderer>().bounds;
            foreach(var h in tutorial.Holds) {
                var c=h.GetComponent<OrientedHoldContact>();var bounds=new Bounds(c.transform.TransformPoint(c.LocalBounds.center),Vector3.zero);
                for(int i=0;i<8;i++){var b=c.LocalBounds;bounds.Encapsulate(c.transform.TransformPoint(new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z)));}
                bool overlaps=panelBounds.min.x<bounds.max.x && panelBounds.max.x>bounds.min.x && panelBounds.min.y<bounds.max.y && panelBounds.max.y>bounds.min.y;
                Check(!overlaps,"Tutorial hint covers "+h.HoldId);
            }
            Check(Mathf.Abs(panel.localPosition.y-tutorial.Wall.JumpHoldHeight)<.14f,"Tutorial hint detached from jump hold");
            Capture("tutorial-hint",new Vector3(4,1.52f,.45f),.30f);
            var captureDestination=(Transform)typeof(DemoRopeTraverse).GetField("destination",Private).GetValue(rope);captureDestination.gameObject.SetActive(false);rope.StoneRun.gameObject.SetActive(false);
            lower.MovingRoot.GetComponent<Renderer>().forceRenderingOff=false;foreach(var h in lower.Holds)foreach(var r in h.GetComponentsInChildren<Renderer>())r.forceRenderingOff=false;lower.Wall.SetLongHoldReveal(1);
            Capture("main-jump",new Vector3(-4,1.7f,.45f),.65f);
            Capture("lower-arrival",lower.transform.TransformPoint(new Vector3(-.08f,.18f,.45f)),.4f);
            CheckSummitCharge(lower,"lower-summit-charge");
            captureDestination.gameObject.SetActive(true);
            CheckSummitCharge(rope.MainRun,"upper-summit-charge");
            CheckSummitCharge(tutorial,"tutorial-summit-charge");
            tutorial.GetComponent<DemoRopeTraverse>().EnterRest();
            Check(GameObject.Find("Summit trail sign")==null,"Unused trail arrow remains");
            SessionState.EraseBool(Key);Debug.Log("HOLD_PHOTO_CHECKS_PASS");EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);SessionState.EraseBool(Key);EditorApplication.Exit(1);}
    }
}
