#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Runs the production bridge + mesh with actual Unity types; no live XR provider required.
public static class ReachBallRenderingChecks {
    static int count;
    static void Check(bool value,string name) { if(!value)throw new Exception(name);count++;Debug.Log("BALL RENDER PASS "+name); }
    static void Set(object target,string field,object value) {target.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);}
    public static void Run() {
        try {
            var root=new GameObject("isolated bridge checks");root.SetActive(false);
            var bridge=root.AddComponent<ReachUnityPlatformBridge>();
            var target=GameObject.CreatePrimitive(PrimitiveType.Sphere);var palm=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var start=new GameObject("start");var region=new GameObject("return region");
            Set(bridge,"target",target);Set(bridge,"palm",palm);Set(bridge,"start",start);Set(bridge,"region",region);
            var material=new Material(Shader.Find("Hidden/Internal-Colored"));
            using(var stroke=new ReachObservedTrail(root.transform,material)) {
                Set(bridge,"observedTrail",stroke);
                var frame=JsonUtility.FromJson<ReachUnityPlatformBridge.Display>(File.ReadAllText(Environment.GetEnvironmentVariable("REACH_BALL_DISPLAY")));
                Check(frame.hasGuidanceBall&&frame.hasPalm&&frame.guidanceState!=null,"actual Swift display decodes separate ball and hand");
                bridge.Render(frame);
                Check(target.activeSelf&&!palm.activeSelf&&!start.activeSelf&&!region.activeSelf,"guide visible without blue hand/start/return markers");
                Check(Vector3.Distance(target.transform.position,new Vector3(frame.guidanceBall.x,frame.guidanceBall.y,-frame.guidanceBall.z))<.00001f,"existing canonical-to-Unity transform");
                Check(frame.guidanceBall!=frame.palm,"guide and observed hand DTO data remain independent");
                var ball=target.transform.position;bridge.Render(frame);
                Check(target.transform.position==ball,"unchanged paused packet cannot drift via smoothing");
                frame.trailKey="segments";frame.showTrail=true;frame.demo=false;
                frame.trail=new[]{new ReachUnityPlatformBridge.Point(Vector3.zero),new ReachUnityPlatformBridge.Point(Vector3.right*.1f),new ReachUnityPlatformBridge.Point(Vector3.right*10),new ReachUnityPlatformBridge.Point(Vector3.right*10.1f)};
                frame.trailSegments=new[]{0,0,1,1};stroke.Apply(frame,Matrix4x4.identity);
                Check(stroke.SegmentCount==2,"solid segments do not bridge 9.9m tracking gap");
                frame.trailSegments=new[]{0,0,0,0};
                stroke.Apply(frame,Matrix4x4.identity,.004f,Color.cyan);
                Check(stroke.SegmentCount==3,"a changed segment map updates the continuous stroke");
                frame.trailKey="";stroke.Apply(frame,Matrix4x4.identity);Check(stroke.SegmentCount==0,"empty attempt key clears mesh");
                frame.trailKey="new movement";frame.trail=Array.Empty<ReachUnityPlatformBridge.Point>();frame.trailSegments=Array.Empty<int>();
                bridge.Render(frame);Check(stroke.SegmentCount==0,"movement reset clears immediately despite refresh throttle");
                frame.hasGuidanceBall=false;frame.hasPalm=false;frame.showTrail=false;bridge.Render(frame);
                Check(!target.activeSelf&&!palm.activeSelf&&stroke.SegmentCount==0,"stop hides guide, hand and trail");
            }
            UnityEngine.Object.DestroyImmediate(material);UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(palm);UnityEngine.Object.DestroyImmediate(start);UnityEngine.Object.DestroyImmediate(region);
            Debug.Log("BALL RENDER COMPLETE: "+count+" checks");EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
