#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.MountainMinimap;

// Keep the imported check entry point, but validate #180's pedestal-free presentation.
public static class DioramaPedestalChecks
{
    [MenuItem("Tools/SuperVision/Environment/Verify Floating Diorama Cliff Handoff")]
    public static void Run()
    {
        var root=new GameObject("Temporary floating diorama checks");
        var intro=root.AddComponent<DioramaEntrySequence>();
        void Set(string name,object value)=>typeof(DioramaEntrySequence).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(intro,value);
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        try {
            Check(typeof(DioramaEntrySequence).GetField("platform",BindingFlags.NonPublic|BindingFlags.Instance)==null,
                "Old rock pedestal must not be owned by the floating entry");
            var map=new GameObject("Map").AddComponent<MountainMapSceneView>();map.transform.SetParent(root.transform);
            var presentation=root.AddComponent<DioramaEntryPresentation>();presentation.Initialize(map);
            var rock=new GameObject("Cliff transition").transform;rock.SetParent(root.transform);rock.gameObject.SetActive(false);
            Set("map",map);Set("presentation",presentation);Set("rock",rock);
            Set("finalRockScale",Vector3.one);Set("finalRockRotation",Quaternion.identity);
            Set("emergenceDepth",2f);Set("pedestalScale",Vector3.one*.2f);Set("finalMapScale",Vector3.one*.105f);
            Set("startMapRotation",Quaternion.identity);Set("miniatureBase",new Vector3(0,-.5f,.6f));
            var setMiniature=typeof(DioramaEntrySequence).GetMethod("SetMiniature",BindingFlags.NonPublic|BindingFlags.Instance);
            foreach(float degrees in new[]{0f,90f,180f,360f}) {
                setMiniature.Invoke(intro,new object[]{degrees,1.30f});
                Check(Quaternion.Angle(map.transform.rotation,Quaternion.Euler(0,degrees,0))<.001f,"Model turn changed");
                Check(!rock.gameObject.activeSelf,"Cliff growth mesh must stay hidden during floating rotation");
            }
            Set("floatingAge",intro.floatPeriodSeconds*.25f);setMiniature.Invoke(intro,new object[]{0f,1.30f});
            Check(Mathf.Abs(map.transform.position.y-(-.5f+intro.floatAmplitude))<.00001f,"Floating amplitude lost");
            Set("<CurrentStage>k__BackingField",DioramaEntrySequence.Stage.Flying);
            var start=map.transform.position;var destination=new Vector3(.4f,0,.8f);
            Set("flightPosition",start);Set("flightRotation",Quaternion.identity);Set("flightScale",map.transform.localScale);
            Set("finalMapPosition",destination);Set("finalMapRotation",Quaternion.Euler(0,90,0));Set("finalMapScale",Vector3.one*.105f);
            for(int i=0;i<20 && intro.CurrentStage==DioramaEntrySequence.Stage.Flying;i++){
                intro.Step(default,default,i*.05,.05f);
                Check(!rock.gameObject.activeSelf,"Cliff appeared before the miniature finished flying");
            }
            Check(Vector3.Distance(map.transform.position,destination)<.0001f,"Map flight did not reach the original destination");
            Check(Quaternion.Angle(map.transform.rotation,Quaternion.Euler(0,90,0))<.001f,"Map flight rotation changed");
            for(int i=0;i<50 && intro.CurrentStage!=DioramaEntrySequence.Stage.Growing;i++)intro.Step(default,default,i*.05,.05f);
            Check(intro.CurrentStage==DioramaEntrySequence.Stage.Growing && rock.gameObject.activeSelf,
                "Hidden cliff must activate at growth even without a pedestal prefab");
            Check(Vector3.Distance(rock.localScale,Vector3.one*.5f)<.00001f,"Cliff must start at half size");
            Check(Mathf.Abs(rock.position.y+2)<.00001f,"Half-size cliff must begin underground");
            var emerge=typeof(DioramaEntrySequence).GetMethod("SetRockEmergence",BindingFlags.NonPublic|BindingFlags.Instance);
            float previousSize=.5f,previousY=-2;
            for(int i=0;i<=100;i++) {
                emerge.Invoke(intro,new object[]{i/100f});
                Check(rock.localScale.x>=previousSize && rock.localScale.x<=1,"Growth must be monotonic 50–100%");
                Check(rock.position.y>=previousY,"Emergence must rise without sinking back");
                previousSize=rock.localScale.x;previousY=rock.position.y;
            }
            Check(rock.localScale==Vector3.one && rock.position==Vector3.zero,"Final pose must match live cliff exactly");
            Debug.Log("FLOATING_DIORAMA_HANDOFF_PASS no pedestal/floating/rotation/flight/hidden cliff/growth handoff");
            presentation.Dispose();
        } finally {
            Set("disposed",true);UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
