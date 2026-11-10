#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.MountainMinimap;

public static class DioramaPedestalChecks
{
    [MenuItem("Tools/SuperVision/Environment/Verify Following Diorama Pedestal")]
    public static void Run()
    {
        var root=new GameObject("Temporary pedestal checks");
        var intro=root.AddComponent<DioramaEntrySequence>();
        void Set(string name,object value)=>typeof(DioramaEntrySequence).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(intro,value);
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        try {
            var map=new GameObject("Map").AddComponent<MountainMapSceneView>();map.transform.SetParent(root.transform);
            var platform=new GameObject("Platform").transform;platform.SetParent(map.transform,false);
            platform.localPosition=Vector3.down*.02f;platform.localScale=Vector3.one*.8f;
            var rock=new GameObject("Cliff transition").transform;rock.SetParent(root.transform);
            Set("map",map);Set("platform",platform);Set("rock",rock);
            Set("<CurrentStage>k__BackingField",DioramaEntrySequence.Stage.Flying);
            var start=new Vector3(.2f,-.5f,.6f);map.transform.position=start;map.transform.localScale=Vector3.one*.13f;
            var destination=new Vector3(.4f,0,.8f);
            Set("flightPosition",start);Set("flightRotation",Quaternion.identity);Set("flightScale",map.transform.localScale);
            Set("finalMapPosition",destination);Set("finalMapRotation",Quaternion.Euler(0,90,0));Set("finalMapScale",Vector3.one*.105f);
            var offset=platform.localPosition;var scale=platform.localScale;
            for(int i=0;i<50 && intro.CurrentStage!=DioramaEntrySequence.Stage.Growing;i++)intro.Step(default,default,i*.05,.05f);
            Check(Vector3.Distance(map.transform.position,destination)<.0001f,"Original map flight did not finish");
            Check(Quaternion.Angle(map.transform.rotation,Quaternion.Euler(0,90,0))<.001f,"Original map rotation changed");
            Check(platform.gameObject.activeSelf && platform.localScale==scale,"Support disappeared or independently shrank");
            Check(platform.localPosition==offset && Vector3.Distance(platform.position,map.transform.TransformPoint(offset))<.0001f,"Support detached during flight");
            Check(intro.CurrentStage==DioramaEntrySequence.Stage.Growing,"Original cliff growth did not begin");
            map.UpdateBillboard(new Vector3(1,1,-1),1);
            Check(Vector3.Distance(platform.position,map.transform.TransformPoint(offset))<.0001f,"Support detached during head-facing rotation");
            typeof(DioramaEntrySequence).GetMethod("RestoreMap",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(intro,null);
            Check(platform.localPosition==offset && platform.localScale==scale,"Map completion detached support");
            Debug.Log("FOLLOWING_PEDESTAL_PASS original flight/rotation/scale, attached support, cliff transition, billboard and completion");
        } finally {
            Set("disposed",true);UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
