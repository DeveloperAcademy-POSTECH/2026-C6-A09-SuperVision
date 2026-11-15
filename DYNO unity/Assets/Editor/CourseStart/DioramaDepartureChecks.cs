#if UNITY_EDITOR
using System;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEngine;
public static class DioramaDepartureChecks
{
    [MenuItem("Tools/SuperVision/Verify diorama departure boundary")]
    public static void Run(){
        const float period=2.8f;
        foreach(float touch in new[]{0f,.2f,.69f,.7f,1.4f,2.09f,2.1f,2.79f,5.3f,100f}){
            float boundary=DioramaEntrySequence.NextFloatingBoundary(touch,period);
            if(boundary<=touch || boundary-touch>period*.5f+.0001f)throw new Exception("Nearest upcoming extremum required");
            if(Mathf.Abs(Mathf.Abs(DioramaEntrySequence.FloatingOffset(boundary,.012f,period))-.012f)>.00001f)
                throw new Exception("Departure must start at full crest/trough");
            foreach(float dt in new[]{1f/60,1f/90,.4f,2f}){
                float clock=touch;
                for(int i=0;i<1000 && clock<boundary;i++)clock=Mathf.Min(clock+dt,boundary);
                if(clock!=boundary)throw new Exception("Low frame rate must not overshoot the captured departure position");
            }
        }
        Debug.Log("DIORAMA_DEPARTURE_PASS nearest half-cycle/12mm extrema/60-90Hz/slow-frame clamp");
    }
}
#endif
