using System;
using System.IO;
using SuperVision.ExperimentalClimb;
using SuperVision.ReachData;
using UnityEditor;
using UnityEngine;

public static class HeightChallengeSpacingChecks
{
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    public static void Run()
    {
        try
        {
            int profiles=0,direct=0;
            foreach(var sample in new[]{(145,.14f),(155,.16f),(165,.18f),(175,.20f),(185,.22f)})
            {
                var input=ReachWorkspaceReader.Read(File.ReadAllText($"../Native/Assets/ReleaseGameProfiles/height-{sample.Item1}-left.json"));
                foreach(bool longer in new[]{false,true})
                {
                    var title=FloatingReachInput.PrepareMeasuredCourse(input,-1,longer,()=>throw new Exception("Unexpected title example"),default,sample.Item2);
                    Require(!title.UsesExampleLayout && Mathf.Abs(title.ChallengeExtraRise-sample.Item2)<.000001f,"Title profile lost its spacing");
                    foreach(bool final in new[]{false,true})
                    {
                        var route=title.PreparedCourse(longer,main:true,final:final);
                        VerticalFloatingChecks.VerifyLayout(route);
                        foreach(var pair in route.PersonalizedTransitions)
                            Require((pair.Offset-(pair.Target-pair.Start)-Vector3.up*sample.Item2).magnitude<.00001f,"Wrong title rise");
                        profiles++;
                    }
                    var measured=FloatingReachInput.PrepareMeasuredCourse(input,0,longer,()=>throw new Exception("Unexpected measured example"),default,sample.Item2);
                    Require(Mathf.Abs(measured.ChallengeExtraRise-.20f)<.000001f,"Direct measurement must ignore title height");
                    VerticalFloatingChecks.VerifyLayout(measured.PreparedCourse(longer,main:true,final:true));
                    direct++;
                }
                Debug.Log($"TITLE_HEIGHT_PROFILE_PASS height={sample.Item1} rise={sample.Item2:F2}");
            }
            foreach(int hand in new[]{0,1})
            {
                string side=hand==0?"left":"right";
                var insufficient=new Result{affectedSide=side,workflowStatus="completed",arms=new[]{new Arm{hand=side,workflowStatus="completed",assumedRegion=new AssumedRegion{status="insufficient"}}}};
                var fallback=FloatingReachInput.PrepareMeasuredCourse(insufficient,hand,false,PersonalizedExperiment.BundledMeasurementReader(),default,.14f);
                Require(fallback.UsesExampleLayout && Mathf.Abs(fallback.ChallengeExtraRise-.20f)<.000001f,"Direct fallback inherited title rise");
            }
            Debug.Log($"HEIGHT_CHALLENGE_SPACING_PASS titleLayouts={profiles} directMeasurements={direct} directMirroredFallbacks=2");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
