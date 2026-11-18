using System;
using System.Collections.Generic;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEngine;
public static class BilateralAudioChecks
{
    public static void Run(){try{Verify();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    public static void Verify(){
        var events=new List<string>();var s=new BilateralSoundTiming{Emit=events.Add};
        Action<string> expect=w=>{string got=string.Join(",",events);if(got!=w)throw new Exception("Expected "+w+" got "+got);events.Clear();};
        s.Step(1,0,false,0);expect("");s.Step(3,.1,false,0);expect("TwoHands");s.Step(3,1,false,0);expect("");
        s.Reset();s.Step(2,2,false,0);s.Step(2,2.16,false,0);expect("OneHand");s.Step(3,2.5,false,0);expect("SecondHandClick");
        s.Reset();s.Step(1,3,false,0);s.Step(3,3.2,false,0);expect("OneHand,SecondHandClick");
        s.Reset();s.Step(3,4,true,0);expect("TwoHands");
        s.Step(3,4.4,true,.4f);s.Step(3,4.6,true,.6f);s.Step(3,4.9,true,.9f);s.Step(3,5.4,true,1.4f);s.Step(3,6,true,2);expect("Charge1,Charge2,Charge3");
        s.Step(0,7,false,0);s.Step(3,8,true,0);s.Step(3,8.4,true,.4f);expect("TwoHands,Charge1");
        s.Reset();s.Step(1,9,false,0);s.Reset();s.Step(0,10,false,0);expect("");
        s.Step(1,11,false,0);s.Step(0,11.05,false,0);s.Step(0,12,false,0);expect("");
        foreach(var name in new[]{"OneHand","TwoHands","SecondHandClick","Charge1","Charge2","Charge3"}){
            var clip=Resources.Load<AudioClip>("ClimbingAudio/Bilateral/"+name);if(clip==null || clip.length<=0)throw new Exception("Missing audio "+name);
        }
        Debug.Log("BILATERAL_AUDIO_PASS paired/staggered/release/reset/charge tiers/assets");
    }
}
