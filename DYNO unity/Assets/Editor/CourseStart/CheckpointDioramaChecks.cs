#if UNITY_EDITOR
using System;
using System.Reflection;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.MountainMinimap;
using UnityEditor;
using UnityEngine;

public static class CheckpointDioramaChecks
{
    static int checks;
    static void Check(bool ok,string message){if(!ok)throw new Exception("Checkpoint: "+message);checks++;}
    static void Set(object value,string name,object field)=>value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(value,field);
    static GameObject Child(string name,Transform parent){var go=new GameObject(name);go.transform.SetParent(parent,false);return go;}
    [MenuItem("Tools/SuperVision/Verify checkpoint diorama transitions")]
    public static void Run()
    {
        checks=0;
        foreach(bool stone in new[]{false,true}) Verify(stone);
        Debug.Log("CHECKPOINT_DIORAMA_PASS checks="+checks+" both checkpoints / same minimap / one-hand touch / stale-loss-future rejection / pause rearm / reset / no scenery or camera move / deferred reveal / stone activation / cleanup");
    }
    static void Verify(bool stone)
    {
        var root=new GameObject("Checkpoint regression fixture"){hideFlags=HideFlags.HideAndDontSave};
        GameObject ownedCamera=null;
        MountainMapPublisher maps=null;
        try
        {
            if(Camera.main==null){ownedCamera=Child("Fixture camera",root.transform);ownedCamera.AddComponent<Camera>().tag="MainCamera";ownedCamera.transform.position=Vector3.up*1.4f;}
            var camera=Camera.main;var cameraPosition=camera.transform.position;var cameraRotation=camera.transform.rotation;
            maps=root.AddComponent<MountainMapPublisher>();
            var map=Child("Shared map",root.transform).AddComponent<MountainMapSceneView>();
            var model=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("DioramaMinimap"),map.transform,false);
            Bounds bounds=default;bool first=true;
            foreach(var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var b=MountainMapSceneView.LocalBounds(renderer,map.transform);
                if(first){bounds=b;first=false;}else bounds.Encapsulate(b);
            }
            Set(map,"focusBounds",bounds);Set(maps,"view",map);
            map.transform.SetPositionAndRotation(new Vector3(.6f,.7f,.5f),Quaternion.Euler(0,35,0));map.transform.localScale=Vector3.one*.105f;
            var home=map.transform.position;var rotation=map.transform.rotation;var scale=map.transform.localScale;int mapID=map.GetInstanceID();
            var frame=Child("Input frame",root.transform).transform;frame.SetPositionAndRotation(new Vector3(1,.2f,3),Quaternion.Euler(0,25,0));
            var rope=frame.gameObject.AddComponent<DemoRopeTraverse>();
            var scenery=Child("Old scenery",frame).transform;scenery.localPosition=new Vector3(0,-2,-.3f);scenery.localRotation=Quaternion.Euler(0,7,0);
            var checkpoint=scenery.localPosition;var sceneryRotation=scenery.localRotation;
            var destination=Child("Next map",scenery).transform;destination.gameObject.SetActive(false);
            var main=Child("Next run",destination).AddComponent<ExperimentalClimbRun>();
            var wall=Child("Empty wall fixture",main.transform).AddComponent<ClimbBackdropView>();Set(main,"summitBackdrop",wall);
            Set(rope,"scenery",scenery);Set(rope,"checkpoint",checkpoint);Set(rope,"destination",destination);
            Set(rope,"mainFrame",main.transform);Set(rope,"<MainRun>k__BackingField",main);
            Set(rope,"rockMaterial",new Material(Resources.Load<Shader>("CliffSurface")));
            ExperimentalClimbRun stoneRun=null;
            if(stone){stoneRun=Child("Stone run",frame).AddComponent<ExperimentalClimbRun>();stoneRun.gameObject.SetActive(false);Set(rope,"<StoneRun>k__BackingField",stoneRun);}
            double now=10;const float dt=1f/90;
            void Tick(ClimbHandFrame l=default,ClimbHandFrame r=default){now+=dt;rope.Step(l,r,now,dt);}
            ClimbHandFrame Hand(Vector3 world,double time)=>new ClimbHandFrame{tracked=true,contact=frame.InverseTransformPoint(world),wrist=frame.InverseTransformPoint(world),sourceTime=time};
            Tick();var sequence=rope.CheckpointDiorama;
            Check(sequence!=null && maps.IntroActive && maps.MapRoot==map.transform,"Existing map leased, not replaced");
            for(int i=0;i<150;i++)Tick();
            Check(sequence.Phase==CheckpointDioramaTouch.Stage.WaitingForTouch && !sequence.Accepted,"Arrival requires deliberate touch");
            for(int i=0;i<12;i++)Tick(Hand(sequence.TouchPoint,now));
            Check(!sequence.Accepted,"Hand already inside at arrival must leave before confirming");
            Tick(Hand(sequence.TouchPoint+Vector3.up*.5f,now));
            for(int i=0;i<12;i++)Tick(Hand(sequence.TouchPoint,now-1));
            Check(!sequence.Accepted,"Stale samples cannot confirm");
            for(int i=0;i<12;i++)Tick(Hand(sequence.TouchPoint,now+1));
            Check(!sequence.Accepted,"Future samples cannot confirm");
            var pausedPose=map.transform.position;
            sequence.Step(Hand(sequence.TouchPoint,now),default,now,0);
            Check(map.transform.position==pausedPose && !sequence.Accepted,"Zero elapsed time cannot animate or confirm");
            Tick(Hand(sequence.TouchPoint,now));
            Check(!sequence.Accepted,"Tracking recovery inside the model needs a new approach");
            sequence.SuspendInput();Tick(Hand(sequence.TouchPoint,now));
            Check(!sequence.Accepted,"Pause resume requires a fresh hand approach");
            // Reset the resting checkpoint while the map is borrowed; the same map must be restored.
            rope.ReturnToCheckpoint();Check(!maps.IntroActive && map.transform.position==home,"Reset restores shared map");
            Tick();sequence=rope.CheckpointDiorama;
            for(int i=0;i<150;i++)Tick();
            Check(!sequence.Accepted && rope.DestinationOpacity==0 && !destination.gameObject.activeSelf,"Reset cannot carry a prior confirmation or reveal");
            Tick(Hand(sequence.TouchPoint+Vector3.up*.5f,now));
            Tick(Hand(sequence.TouchPoint,now));
            Check(sequence.Accepted && rope.Phase==DemoRopeTraverse.Stage.Rest,"One fresh hand latches once, without immediate map reveal");
            int frames=0;
            while(rope.Phase==DemoRopeTraverse.Stage.Rest && frames++<400)Tick(Hand(sequence.TouchPoint,now));
            Check(rope.Phase==DemoRopeTraverse.Stage.Approach && sequence.Complete,"Touch returns map before revealing next stage");
            Check(map.GetInstanceID()==mapID && map.transform.position==home && map.transform.rotation==rotation && map.transform.localScale==scale && !maps.IntroActive,"Exact minimap handoff");
            Check(main.IsPaused && (stoneRun==null || stoneRun.IsPaused),"Gameplay waits for map reveal");
            for(int i=0;i<90;i++)Tick();
            Check(rope.Phase==DemoRopeTraverse.Stage.Approach && rope.DestinationOpacity>0 && rope.DestinationOpacity<1 && rope.Resting,"Map fades in while timer remains resting");
            var growthField = typeof(ExperimentalClimbRun).GetField("holdGrowthProgress", BindingFlags.Instance | BindingFlags.NonPublic);
            float Growth(ExperimentalClimbRun run) => (float)growthField.GetValue(run);
            Check(Growth(main)==0 && (stoneRun==null || Growth(stoneRun)==0),"Holds stay hidden during the rock reveal");
            for(int i=0;i<120 && rope.DestinationOpacity<1;i++)Tick();
            Check(rope.Phase==DemoRopeTraverse.Stage.Approach && main.IsPaused && (stoneRun==null || stoneRun.IsPaused),
                "Rock is fully visible before gameplay is enabled");
            for(int i=0;i<30;i++)Tick();
            Check(Growth(main)>0 && Growth(main)<1 && (stoneRun==null || Growth(stoneRun)==Growth(main)),
                "Holds grow in order after the rock is visible");
            for(int i=0;i<120 && rope.Phase==DemoRopeTraverse.Stage.Approach;i++)Tick();
            Check(Growth(main)==1 && (stoneRun==null || Growth(stoneRun)==1),"Hold growth completes before entering next stage");
            Check(rope.DestinationOpacity==1 && rope.Phase==(stone?DemoRopeTraverse.Stage.ApproachStone:DemoRopeTraverse.Stage.Climb),"Correct next stage for each checkpoint");
            Check(stoneRun==null || !stoneRun.IsPaused,"Stone play activated only after reveal");
            Check(scenery.localPosition==checkpoint && scenery.localRotation==sceneryRotation,"No automatic scenery retreat or rotation");
            Check(camera.transform.position==cameraPosition && camera.transform.rotation==cameraRotation,"Live camera pose unchanged");
            Check(root.GetComponentsInChildren<MountainMapSceneView>(true).Length==1,"Only one diorama");
        }
        finally
        {
            // Avoid the publisher's runtime delayed destruction in this Edit Mode fixture.
            foreach(var sequence in root.GetComponentsInChildren<CheckpointDioramaTouch>(true))sequence.Dispose();
            if(maps!=null)Set(maps,"view",null);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
