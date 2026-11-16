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
        foreach(float t in new[]{0f,.75f,1.5f,2.25f,3f,4.5f}) {
            float expected=(t==1.5f || t==4.5f)?1f:(t==.75f || t==2.25f)?.5f:0f;
            if(Mathf.Abs(DioramaEntryPresentation.PulseAtSeconds(t)-expected)>.00001f)
                throw new Exception("Audio envelope / light phase mismatch at "+t);
        }
        var reference=Measure(0);
        foreach(int proximity in new[]{1,2})
        {
            var nearby=Measure(proximity);
            for(int i=0;i<reference.Length;i++)
                if(Mathf.Abs(reference[i]-nearby[i])>.000001f)throw new Exception("Hand proximity changed pulse phase or brightness at sample "+i);
        }
        Debug.Log("DIORAMA_GLOW_PASS single bright white silhouette; constant/alternating nearby hand preserves every pulse sample; accepted-touch/departure fade preserved");
    }
    // 0: no nearby hand; 1: always nearby; 2: repeatedly approach and withdraw.
    static float[] Measure(int proximity){
        var root=new GameObject("Outline regression fixture");
        var map=root.AddComponent<MountainMapSceneView>();
        var glow=root.AddComponent<DioramaEntryPresentation>();
        try{
            glow.Initialize(map);float peak=0,minimum=1,age=0;const float dt=1f/90;
            var samples=new float[900];
            var edge=root.transform.Find("Entry outline only/Bright silhouette").GetComponent<Renderer>();
            var outline=root.transform.Find("Entry outline only");
            if(outline.Find("Soft outer light")!=null || outline.GetComponentsInChildren<Renderer>(true).Length!=1)
                throw new Exception("Only the inner white silhouette may be rendered; outer halo must be absent");
            for(int i=0;i<900;i++){
                age+=dt;
                bool nearby=proximity==1 || (proximity==2 && i%60<30);
                glow.Step(age,dt,true,nearby);
                samples[i]=glow.PulseStrength;
                if(age>3)minimum=Mathf.Min(minimum,glow.PulseStrength);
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
            if(peak<.85f || minimum>.15f)throw new Exception("White silhouette must still breathe, not stay permanently lit");
            float before=glow.PulseStrength;
            var renderer=root.transform.Find("Entry outline only/Bright silhouette").GetComponent<Renderer>();
            var displayed=renderer.sharedMaterial.GetColor("_Color");
            var expected=new Color(3f,3f,3f,1f);
            if(Vector3.Distance(new Vector3(displayed.r,displayed.g,displayed.b),new Vector3(expected.r,expected.g,expected.b))>.001f ||
                Mathf.Abs(displayed.a-.9f*before)>.001f)throw new Exception("Fixed white must preserve pulse alpha");
            glow.Step(age,0,true,false);
            if(glow.PulseStrength!=before)throw new Exception("Zero elapsed time changed the glow");
            for(int i=0;i<90;i++){age+=dt;glow.Step(age,dt,true,true);}
            if(!glow.IsPulsing)throw new Exception("Nearby hand must keep the glow running");
            for(int i=0;i<90;i++)glow.Step(age,dt,false,true);
            if(glow.IsPulsing || glow.PulseStrength>.02f || glow.HelpOpacity!=0)throw new Exception("Departure must hide glow/help");
            return samples;
        }finally{glow.Dispose();UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
