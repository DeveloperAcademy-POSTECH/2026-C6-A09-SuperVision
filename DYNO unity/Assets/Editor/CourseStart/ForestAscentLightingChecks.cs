#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class ForestAscentLightingChecks
{
    [MenuItem("Tools/SuperVision/Environment/Verify ascent lighting")]
    public static void Run()
    {
        var scene=EditorSceneManager.OpenPreviewScene("Assets/Scenes/Lv_Forest_ClimbEnvironment.unity");
        try
        {
            var env=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<ForestClimbEnvironment>(true)).Single();
            var visuals=env.transform.Find("Lv_Forest Environment");
            var light=visuals.GetComponentsInChildren<Light>(true).Single();
            var volume=visuals.GetComponentsInChildren<Volume>(true).Single(v=>v.isGlobal);
            var lightPosition=light.transform.position;var lightRotation=light.transform.rotation;
            var intensity=light.intensity;var profile=volume.sharedProfile;
            var terrain=visuals.GetComponentInChildren<Terrain>(true);var terrainData=terrain.terrainData;
            var bind=typeof(ForestClimbEnvironment).GetMethod("BindVisuals",BindingFlags.Instance|BindingFlags.NonPublic);
            bind.Invoke(env,null);bind.Invoke(env,null);
            var lighting=env.transform.Find("Forest lighting and grading");
            Check(lighting!=null && env.GetComponentsInChildren<Light>(true).Length==1,"One persistent authored light, no duplicate on rebinding");
            Check(light.transform.parent==lighting && volume.transform.parent==lighting,"Authored light and global grade separated from scenery");
            Check(light.transform.position==lightPosition && Quaternion.Angle(lightRotation,light.transform.rotation)<.001f,"Original light world pose retained");
            Check(light.intensity==intensity && volume.sharedProfile==profile,"Original lighting intensity and grade retained");
            foreach(bool visible in new[]{true,false,true,false,true})
            {
                // Same root activation used on either side of the 50% rope threshold.
                visuals.gameObject.SetActive(visible);
                Check(light.isActiveAndEnabled && volume.isActiveAndEnabled,"Light and grade survive both directions across rope threshold");
                Check(terrain.gameObject.activeInHierarchy==visible && terrain.terrainData==terrainData,"Terrain still hides/returns without changing data");
            }
            env.Restore();Check(!lighting.gameObject.activeSelf,"Lighting disabled when leaving environment");
            Debug.Log("FOREST_ASCENT_LIGHTING_PASS: real scene; one authored light and global grade survive forest hide/return; original pose/intensity/profile/terrain retained; exit cleanup verified");
        }
        finally{EditorSceneManager.ClosePreviewScene(scene);}
    }
    static void Check(bool value,string message){if(!value)throw new Exception("FOREST_ASCENT_LIGHTING_FAIL: "+message);}
}
#endif
