#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.MountainMinimap;

public static class DioramaPedestalChecks
{
    [MenuItem("Tools/SuperVision/Environment/Verify Stationary Diorama Pedestal")]
    public static void Run()
    {
        var root=new GameObject("Temporary pedestal checks");
        var intro=root.AddComponent<DioramaEntrySequence>();
        void Set(string name,object value)=>typeof(DioramaEntrySequence).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(intro,value);
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        try {
            var map=new GameObject("Map").AddComponent<MountainMapSceneView>();map.transform.SetParent(root.transform);
            var platform=new GameObject("Platform").transform;platform.SetParent(root.transform,false);
            platform.localPosition=Vector3.down*.02f;platform.localScale=Vector3.one*.8f;
            var rock=new GameObject("Cliff transition").transform;rock.SetParent(root.transform);
            Set("map",map);Set("platform",platform);Set("rock",rock);
            Set("platformScale",platform.localScale);Set("finalMapScale",Vector3.one*.105f);
            Set("startMapRotation",Quaternion.identity);Set("miniatureBase",new Vector3(0,-.5f,.6f));
            var pedestalPosition=platform.position;var pedestalRotation=platform.rotation;
            var setMiniature=typeof(DioramaEntrySequence).GetMethod("SetMiniature",BindingFlags.NonPublic|BindingFlags.Instance);
            foreach(float degrees in new[]{0f,90f,180f,360f}) {
                setMiniature.Invoke(intro,new object[]{degrees,1.30f});
                Check(Quaternion.Angle(map.transform.rotation,Quaternion.Euler(0,degrees,0))<.001f,"Original model turn changed");
                Check(platform.position==pedestalPosition && platform.rotation==pedestalRotation,"Pedestal followed model turn");
            }
            Set("<CurrentStage>k__BackingField",DioramaEntrySequence.Stage.Flying);
            var start=new Vector3(.2f,-.5f,.6f);map.transform.position=start;map.transform.localScale=Vector3.one*.13f;
            var destination=new Vector3(.4f,0,.8f);
            Set("flightPosition",start);Set("flightRotation",Quaternion.identity);Set("flightScale",map.transform.localScale);
            Set("finalMapPosition",destination);Set("finalMapRotation",Quaternion.Euler(0,90,0));Set("finalMapScale",Vector3.one*.105f);
            var scale=platform.localScale;
            for(int i=0;i<20 && intro.CurrentStage==DioramaEntrySequence.Stage.Flying;i++)intro.Step(default,default,i*.05,.05f);
            Check(platform.gameObject.activeSelf && platform.localScale==scale,"Pedestal changed during map flight");
            Check(platform.position==pedestalPosition && platform.rotation==pedestalRotation,"Pedestal followed map flight");
            for(int i=0;i<50 && intro.CurrentStage!=DioramaEntrySequence.Stage.Growing;i++)intro.Step(default,default,i*.05,.05f);
            Check(Vector3.Distance(map.transform.position,destination)<.0001f,"Original map flight did not finish");
            Check(Quaternion.Angle(map.transform.rotation,Quaternion.Euler(0,90,0))<.001f,"Original map rotation changed");
            Check(!platform.gameObject.activeSelf && rock.gameObject.activeSelf,"Pedestal must hand off to original cliff growth");
            Check(platform.localScale.magnitude<scale.magnitude*.01f,"Pedestal did not shrink before handoff");
            Check(platform.position==pedestalPosition && platform.rotation==pedestalRotation,"Pedestal moved during shrink");
            Check(intro.CurrentStage==DioramaEntrySequence.Stage.Growing,"Original cliff growth did not begin");
            map.UpdateBillboard(new Vector3(1,1,-1),1);
            Check(platform.position==pedestalPosition && platform.rotation==pedestalRotation,"Pedestal followed minimap billboard");
            typeof(DioramaEntrySequence).GetMethod("RestoreMap",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(intro,null);
            Check(platform.position==pedestalPosition && !platform.gameObject.activeSelf,"Map completion restored old pedestal");
            Debug.Log("STATIONARY_PEDESTAL_PASS original model turn/flight/scale, fixed pedestal, shrink, cliff transition, billboard and completion");
        } finally {
            Set("disposed",true);UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
