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
        Debug.Log("DIORAMA_GLOW_PASS repeated-turn starvation reproduced; single bright white silhouette, no outer halo; original pulse/width/alpha curves and hand/touch fade preserved. oldPeak="+oldPeak+" peak="+peak);
    }
    static float Measure(bool oldRotationGate){
        var root=new GameObject("Outline regression fixture");
        var map=root.AddComponent<MountainMapSceneView>();
        var glow=root.AddComponent<DioramaEntryPresentation>();
        try{
            glow.Initialize(map);float peak=0,age=0;const float dt=1f/90;
            var edge=root.transform.Find("Entry outline only/Bright silhouette").GetComponent<Renderer>();
            var outline=root.transform.Find("Entry outline only");
            if(outline.Find("Soft outer light")!=null || outline.GetComponentsInChildren<Renderer>(true).Length!=1)
                throw new Exception("Only the inner white silhouette may be rendered; outer halo must be absent");
            for(int i=0;i<900;i++){
                age+=dt;
                bool spinning=age>=.35f && (age-.35f)%2.6f<1.1f;
                glow.Step(age,dt,true,oldRotationGate && spinning);
                peak=Mathf.Max(peak,glow.PulseStrength);
                // Keep the inner silhouette's original opacity and width curves.
                var inner=edge.sharedMaterial.GetColor("_Color");
                if(inner.r!=3f || inner.g!=3f || inner.b!=3f)
                    throw new Exception("Inner silhouette must retain neutral HDR white at brightness 3");
                if(Mathf.Abs(inner.a-.90f*glow.PulseStrength)>.00001f)
                    throw new Exception("Original inner pulse opacity changed");
                if(Mathf.Abs(edge.sharedMaterial.GetFloat("_Width")-Mathf.Lerp(.0012f,.0025f,glow.PulseStrength))>.000001f)
                    throw new Exception("Original inner pulse width changed");
            }
            float before=glow.PulseStrength;
            var renderer=root.transform.Find("Entry outline only/Bright silhouette").GetComponent<Renderer>();
            var displayed=renderer.sharedMaterial.GetColor("_Color");
            var expected=new Color(3f,3f,3f,1f);
            if(Vector3.Distance(new Vector3(displayed.r,displayed.g,displayed.b),new Vector3(expected.r,expected.g,expected.b))>.001f ||
                Mathf.Abs(displayed.a-.9f*before)>.001f)throw new Exception("Fixed white must preserve pulse alpha");
            glow.Step(age,0,true,false);
            if(glow.PulseStrength!=before)throw new Exception("Zero elapsed time changed the glow");
            for(int i=0;i<90;i++)glow.Step(age,dt,true,true);
            if(glow.IsPulsing || glow.PulseStrength>.02f)throw new Exception("Hand proximity must still dim the glow");
            for(int i=0;i<225;i++){age+=dt;glow.Step(age,dt,true,false);}
            if(!glow.IsPulsing)throw new Exception("Glow must recover after hand leaves");
            for(int i=0;i<90;i++)glow.Step(age,dt,false,false);
            if(glow.IsPulsing || glow.PulseStrength>.02f || glow.HelpOpacity!=0)throw new Exception("Departure must hide glow/help");
            return peak;
        }finally{glow.Dispose();UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
