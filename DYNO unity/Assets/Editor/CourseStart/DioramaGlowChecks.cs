#if UNITY_EDITOR
using System;
using SuperVision.CourseStart;
using SuperVision.MountainMinimap;
using UnityEditor;
using UnityEngine;
public static class DioramaGlowChecks
{
    [MenuItem("Tools/SuperVision/Verify diorama glow during rotation")]
    public static void Run(){
        float oldPeak=Measure(true),peak=Measure(false);
        if(peak<.85f || peak<oldPeak+.1f)throw new Exception("Repeated head turns must leave enough time for full glow");
        Debug.Log("DIORAMA_GLOW_PASS repeated-turn starvation reproduced; solid white core and breathing halo; hand/touch fade preserved. oldPeak="+oldPeak+" peak="+peak);
    }
    static float Measure(bool oldRotationGate){
        var root=new GameObject("Outline regression fixture");
        var map=root.AddComponent<MountainMapSceneView>();
        var glow=root.AddComponent<DioramaEntryPresentation>();
        try{
            glow.Initialize(map);float peak=0,age=0;const float dt=1f/90;
            var edge=root.transform.Find("Entry outline only/Bright silhouette").GetComponent<Renderer>();
            var halo=root.transform.Find("Entry outline only/Soft outer light").GetComponent<Renderer>();
            for(int i=0;i<900;i++){
                age+=dt;
                bool spinning=age>=.35f && (age-.35f)%2.6f<1.1f;
                glow.Step(age,dt,true,oldRotationGate && spinning);
                peak=Mathf.Max(peak,glow.PulseStrength);
                if(!oldRotationGate && age>3){
                    var core=edge.sharedMaterial.GetColor("_Color");
                    if(core!=Color.white)throw new Exception("Idle core must stay opaque white throughout the breathing cycle");
                    if(Mathf.Abs(edge.sharedMaterial.GetFloat("_Width")-.0025f)>.00001f)throw new Exception("Core width must not breathe");
                    if(Mathf.Abs(halo.sharedMaterial.GetColor("_Color").a-.18f*glow.PulseStrength)>.001f)throw new Exception("Outer halo must retain its pulse");
                }
            }
            float before=glow.PulseStrength;
            var renderer=root.transform.Find("Entry outline only/Bright silhouette").GetComponent<Renderer>();
            var displayed=renderer.sharedMaterial.GetColor("_Color");
            var expected=Color.white;
            if(Vector3.Distance(new Vector3(displayed.r,displayed.g,displayed.b),new Vector3(expected.r,expected.g,expected.b))>.001f ||
                !float.IsFinite(displayed.a) || displayed.a<0 || displayed.a>1)throw new Exception("White core must retain bounded visibility");
            glow.Step(age,0,true,false);
            if(glow.PulseStrength!=before)throw new Exception("Zero elapsed time changed the glow");
            for(int i=0;i<90;i++)glow.Step(age,dt,true,true);
            if(glow.IsPulsing || glow.PulseStrength>.02f || edge.sharedMaterial.GetColor("_Color").a>.02f)throw new Exception("Hand proximity must still dim core and halo");
            for(int i=0;i<225;i++){age+=dt;glow.Step(age,dt,true,false);}
            if(!glow.IsPulsing)throw new Exception("Glow must recover after hand leaves");
            for(int i=0;i<90;i++)glow.Step(age,dt,false,false);
            if(glow.IsPulsing || glow.PulseStrength>.02f || glow.HelpOpacity!=0 || edge.sharedMaterial.GetColor("_Color").a>.02f)throw new Exception("Departure must hide glow/help");
            return peak;
        }finally{glow.Dispose();UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
