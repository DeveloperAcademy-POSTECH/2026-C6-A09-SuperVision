#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Text;
using System.Linq;
using System.IO;
using UnityEngine;
namespace SuperVision.ExperimentalClimb {
    public static class PersonalizedExperiment {
        static readonly string[] FixtureNames={"wide","narrow","asymmetric","insufficient"};
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float RC_PersonalizedSetting(int setting);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_PersonalizedReadBundledMeasurement(byte[] buffer, int capacity);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_PersonalizedReadWorkspace(byte[] buffer,int capacity);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_PersonalizedStatus(string text);
#endif
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_PersonalizedValidateGenerated(string workspace,string request,int enabled,float[] correction);
        public static void ValidateMapping(string workspace,PersonalizedCourse plan) {
#if UNITY_VISIONOS && !UNITY_EDITOR
            GeneratedMappingValidation.Validate(plan,(request,correction)=>{
                string json=JsonUtility.ToJson(request);
                int baseline=RC_PersonalizedValidateGenerated(workspace,json,0,correction);
                return baseline==1?RC_PersonalizedValidateGenerated(workspace,json,1,correction):baseline;
            });
            Debug.Log("[GeneratedMapping] corrections="+plan.MappingCorrections+" maxGain="+plan.MaximumAuditedGain+" amplifiedSteps="+plan.AuditedAmplifiedSteps);
#endif
        }
        public static bool Enabled {
            get {
#if UNITY_VISIONOS && !UNITY_EDITOR
                return RC_PersonalizedSetting(0)==1;
#else
                return Environment.GetEnvironmentVariable("DYNO_PERSONALIZED")=="1";
#endif
            }
        }
        public static bool AmplificationEnabled {
            get {
#if UNITY_VISIONOS && !UNITY_EDITOR
                return RC_PersonalizedSetting(1)==1;
#else
                return true;
#endif
            }
        }
        public static bool UseSyntheticExample {
            get {
#if UNITY_VISIONOS && !UNITY_EDITOR
                return RC_PersonalizedSetting(3)==1;
#else
                return Environment.GetEnvironmentVariable("DYNO_PERSONALIZED_EXAMPLE")=="1";
#endif
            }
        }
        // Title profile spacing is captured on the main thread for a new game.
        public static float DemoChallengeExtraRise {
            get {
#if UNITY_VISIONOS && !UNITY_EDITOR
                return RC_PersonalizedSetting(7);
#else
                if (float.TryParse(Environment.GetEnvironmentVariable("DYNO_FLOATING_CHECK_EXTRA_RISE"),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rise)) return rise;
                return .18f;
#endif
            }
        }
        public static float EndHeight => -.4f;
        public static bool UpperDifficulty {
            get {
#if UNITY_EDITOR
                // Explicit legacy harness override; absent means the same long default as the player.
                string upper=Environment.GetEnvironmentVariable("DYNO_GENERATED_UPPER");
                if(upper=="0"||upper=="1")return upper=="1";
#endif
                return !GeneratedCourseDevelopment.UseShortCourse;
            }
        }
        // Read once for a new session; restart/placement retries keep the captured seed.
        public static int CourseSeed {
            get {
#if UNITY_EDITOR
                if(int.TryParse(Environment.GetEnvironmentVariable("DYNO_GENERATED_SEED"),out int seed))return seed;
#endif
                return GeneratedCourseDevelopment.NextSeed();
            }
        }
        public static string FixtureName {
            get {
#if UNITY_VISIONOS && !UNITY_EDITOR
                int index=Mathf.Clamp(Mathf.RoundToInt(RC_PersonalizedSetting(5)),0,FixtureNames.Length-1);
                return FixtureNames[index];
#else
                return Environment.GetEnvironmentVariable("DYNO_GENERATED_FIXTURE")??"wide";
#endif
            }
        }
        #if UNITY_EDITOR
        public static Func<string> EditorDefaultFixtureReader;
#endif
        public static string ReadDefaultFixture() {
#if UNITY_EDITOR
            if(EditorDefaultFixtureReader!=null)return EditorDefaultFixtureReader();
#endif
            return ReadFixture(FixtureName);
        }
        public static string ReadSyntheticFixture() => ReadFixture(FixtureName);
        static string ReadFixture(string name) {
            var asset=Resources.Load<TextAsset>("GeneratedWorkspaces/"+name);
            if(asset==null)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("선택한 테스트 자료가 없습니다.", "The selected test profile couldn’t be found."));
            return asset.text;
        }
        // Capture Unity's project path on the main thread. Only read the example if planning needs it.
        public static Func<string> BundledMeasurementReader()
        {
#if UNITY_EDITOR
            string path = Path.Combine(Application.dataPath, "..", "..", "Native", "Assets", "DebugGameFixtures", "measured-right.json");
            return () => File.ReadAllText(path);
#else
            return ReadBundledMeasurement;
#endif
        }
        public static string ReadBundledMeasurement()
        {
#if UNITY_EDITOR
            return BundledMeasurementReader()();
#elif UNITY_VISIONOS
            var buffer = new byte[4 * 1024 * 1024];
            int size = RC_PersonalizedReadBundledMeasurement(buffer, buffer.Length);
            if (size > 0) return Encoding.UTF8.GetString(buffer, 0, size);
#endif
            throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("내장 환측 측정 자료가 없습니다.", "The built-in affected-side profile couldn’t be found."));
        }
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReadSelectedMeasurement(byte[] buffer, int capacity);
#endif
        public static string ReadSelectedMeasurement() {
#if UNITY_VISIONOS && !UNITY_EDITOR
            int size = RC_ReadSelectedMeasurement(null, 0);
            if (size > 0) {
                var buffer = new byte[size];
                if (RC_ReadSelectedMeasurement(buffer, size) == size) return Encoding.UTF8.GetString(buffer);
            }
#endif
            throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("이번 측정 결과를 찾을 수 없습니다.", "This measurement result couldn’t be found."));
        }
        public static string ReadWorkspace() {
#if UNITY_VISIONOS && !UNITY_EDITOR
            var buffer=new byte[4*1024*1024];int size=RC_PersonalizedReadWorkspace(buffer,buffer.Length);
            if(size>0)return Encoding.UTF8.GetString(buffer,0,size);
#endif
            throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("저장된 실측 자료가 없습니다. 양손 측정 후 다시 시작해 주세요.", "No saved live measurement was found. Measure both hands and try again."));
        }
        static string lastStatus;
        public static void Status(string message) {
            if(lastStatus==message)return;lastStatus=message;
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_PersonalizedStatus(message);
#endif
        }
    }
    // Labels are separate from teammate-owned feedback/eligibility. L/R is only a recommendation.
    public sealed class ChallengePresentation : MonoBehaviour {
        ExperimentalClimbRun run;
        PersonalizedCourse plan;
        TextMesh[] labels;
        static readonly Color ChallengeAccent = new Color(.55f,.38f,.95f,1f);
        [Serializable] sealed class Snapshot {
            public string sessionID,attemptID,frameID,generatedAt,registration="capturedStartHeadYawRebase";
            public bool synthetic;public int seed;public float endHeight,goalHeight,maximumAuditedGain;public int mappingCorrections;public Vector3 registrationOrigin;public Quaternion registrationYaw;
            public Vector3[] contacts;public float[] maxMotorHeights;public int[] recommendedHands;public float[] arrivalHeights,localEndHeights;public CourseStep[] primaryRoute,alternateRoute;public ChallengePair[] challenges;
        }
        [Serializable] sealed class Acquisition {
            public int hold,hand;public float aAcceptedPull,holdPullLimit,remainingPull;public float height;public double time;
            public bool amplificationRequested,amplificationEffective,syntheticInput;
            public Vector3 realWrist,virtualContact,realMeasurementPalm;public bool realMeasurementPalmKnown;
            public float gain;
            public Vector3 plannedUnitDirection;public string plannedDirection,reachStartSource="lastTrackedPreparationGrip";
            public int recommendedHand;public bool reachStartValid,directionMatched;
            public Vector3 realReachStart,realReachDelta;public float realReachDistance,plannedSurfaceExtra;
        }
        [Serializable] sealed class SupportCapRecord {
            public string kind="realMeasurementPalmSupportCap";public int hold,hand;public float bodyHeight,maxMotorHeight;public Vector3 realMeasurementPalm;public bool synthetic;
        }
        string eventPath,planPath;bool snapshotSaved;
        float[] acceptedPulls;bool[] endpointReported;
        Vector3[,] reachStarts;bool[,] startValid;
        LineRenderer[] guides;Material guideMaterial;
        public void Initialize(ExperimentalClimbRun value,PersonalizedCourse course,Material source) {
            run=value;plan=course;
            // Hold text markers and reach guides: development toggle, and never in Release builds.
            labels=GeneratedCourseDevelopment.ShowHoldMarkers&&SuperVision.ReachAmplification.ReachAmplificationLink.DebugBuild()?new TextMesh[run.Count]:null;
            acceptedPulls=new float[plan.Count];endpointReported=new bool[plan.Count];
            run.Motor.Pulled+=(hold,before,after)=>acceptedPulls[hold]+=after-before;
            reachStarts=new Vector3[plan.Pairs.Length,2];startValid=new bool[plan.Pairs.Length,2];
            foreach(var pair in plan.Pairs) {
                run.Holds[pair.A].GetComponent<SuperVision.Climbing.HoldFeedbackController>().SetCourseAccent(ChallengeAccent);
                run.Holds[pair.B].GetComponent<SuperVision.Climbing.HoldFeedbackController>().SetCourseAccent(ChallengeAccent);
            }
            try {
                var folder=Path.Combine(Application.persistentDataPath,"PersonalizedCourses");Directory.CreateDirectory(folder);
                var id=DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff");
                planPath=Path.Combine(folder,id+"-plan.json");
                eventPath=Path.Combine(folder,id+"-events.jsonl");
                run.Motor.Challenge.Acquired+=(hold,hand)=>{
                    var amp=run.GetComponent<SuperVision.ReachAmplification.ReachAmplificationLink>();
                    var frame=run.LatestHand(hand);
                    int pairIndex=Array.FindIndex(plan.Pairs,p=>p.B==hold);var pair=plan.Pairs[pairIndex];
                    bool valid=hand>=0&&hand<2&&startValid[pairIndex,hand]&&frame.tracked;
                    var delta=valid?frame.wrist-reachStarts[pairIndex,hand]:Vector3.zero;
                    try{File.AppendAllText(eventPath,JsonUtility.ToJson(new Acquisition{aAcceptedPull=acceptedPulls[pair.A],holdPullLimit=plan.PullLimitFor(hold),remainingPull=Mathf.Max(0,plan.PullLimitFor(hold)-run.Motor.Height),plannedUnitDirection=pair.UnitDirection,plannedDirection=pair.DirectionLabel,recommendedHand=pair.RecommendedHand,reachStartValid=valid,realReachStart=valid?reachStarts[pairIndex,hand]:Vector3.zero,realReachDelta=delta,realReachDistance=delta.magnitude,directionMatched=valid&&(pair.UnitDirection.sqrMagnitude>.5f?Vector3.Angle(delta,pair.UnitDirection)<=22:PersonalizedCourse.MatchesDirection(delta,pair.Direction)),plannedSurfaceExtra=pair.SurfaceExtra,hold=hold,hand=hand,height=run.Motor.Height,time=Time.realtimeSinceStartupAsDouble,amplificationRequested=PersonalizedExperiment.AmplificationEnabled,amplificationEffective=amp!=null&&amp.Effective&&amp.PareticHand==hand,realWrist=frame.wrist,virtualContact=frame.contact,realMeasurementPalm=frame.measurementPalm,realMeasurementPalmKnown=frame.measurementPalmKnown,gain=amp!=null&&amp.PareticHand==hand?amp.Gain:1,syntheticInput=plan.Input.isSynthetic||run.UsedSimulatedInput})+"\n");}
                    catch(IOException error){Debug.LogWarning("Personalized event not saved: "+error.Message);}
                };
            } catch(IOException error){Debug.LogWarning("Personalized plan not saved: "+error.Message);}
            plan.RealPalmCapped+=(hold,hand,height,cap,palm)=>{
                if(string.IsNullOrEmpty(eventPath))return;
                try{File.AppendAllText(eventPath,JsonUtility.ToJson(new SupportCapRecord{hold=hold,hand=hand,bodyHeight=height,maxMotorHeight=cap,realMeasurementPalm=palm,synthetic=plan.Input.isSynthetic||run.UsedSimulatedInput})+"\n");}
                catch(IOException error){Debug.LogWarning("Support cap record not saved: "+error.Message);}
            };
            if(labels==null)return; // Keep gameplay accents/events above; debug objects are optional.
            guideMaterial=new Material(source);
            guideMaterial.color=Color.cyan;
            guides=new LineRenderer[plan.Pairs.Length];
            for(int i=0;i<guides.Length;i++) {
                var guide=new GameObject("Directional reach guide");guide.transform.SetParent(run.transform,false);
                var line=guide.AddComponent<LineRenderer>();line.sharedMaterial=guideMaterial;line.useWorldSpace=false;
                line.positionCount=2;line.startWidth=.004f;line.endWidth=.001f;line.enabled=false;guides[i]=line;
            }
            var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for(int i=0;i<labels.Length;i++) {
                var obj=new GameObject("Recommended hand");obj.transform.SetParent(run.Holds[i].transform,false);
                labels[i]=obj.AddComponent<TextMesh>();labels[i].font=font;obj.GetComponent<MeshRenderer>().material=font.material;
                labels[i].fontSize=48;
                labels[i].characterSize=Array.Exists(plan.Pairs,p=>p.A==i||p.B==i)?.012f:.008f;
                labels[i].anchor=TextAnchor.LowerCenter;
            }
        }
        void LateUpdate() {
            if(run==null||!run.VisualsFitted)return;
            if(!snapshotSaved&&!string.IsNullOrEmpty(planPath)) {
                snapshotSaved=true;
                try { File.WriteAllText(planPath,JsonUtility.ToJson(new Snapshot {
                    sessionID=plan.Input.sessionID,attemptID=plan.Input.attemptID,frameID=plan.Input.frame.id,generatedAt=plan.Input.generatedAt,
                    synthetic=plan.Input.isSynthetic,seed=plan.Seed,endHeight=plan.EndHeight,goalHeight=plan.GoalHeight,maximumAuditedGain=plan.MaximumAuditedGain,mappingCorrections=plan.MappingCorrections,registrationOrigin=run.transform.position,registrationYaw=run.transform.rotation,contacts=plan.positions.ToArray(),
                    maxMotorHeights=System.Linq.Enumerable.Range(0,plan.Count).Select(plan.PullLimitFor).ToArray(),recommendedHands=plan.RecommendedHands.ToArray(),arrivalHeights=plan.ArrivalHeights.ToArray(),localEndHeights=plan.LocalEndHeights.ToArray(),
                    primaryRoute=plan.PrimaryRoute.ToArray(),alternateRoute=plan.AlternateRoute.ToArray(),challenges=plan.Pairs
                },true)); } catch(IOException error){Debug.LogWarning("Personalized plan not saved: "+error.Message);}
            }
            for(int i=0;i<plan.Pairs.Length;i++) {
                var pair=plan.Pairs[i];
                for(int h=0;h<2;h++) {
                    var frame=run.LatestHand(h);
                    if(!frame.tracked||run.IsPaused)startValid[i,h]=false;
                    else if(run.Motor.Grips.Held(h)==pair.Preparation){reachStarts[i,h]=frame.wrist;startValid[i,h]=true;}
                }
                bool active=pair==run.Motor.Challenge.Current;
                if(guides!=null) {
                    guides[i].enabled=active;
                    if(active){guides[i].SetPosition(0,pair.PreparationEnd);guides[i].SetPosition(1,plan.positions[pair.B]-Vector3.up*run.Motor.Height);}
                }
            }
            for(int i=0;i<plan.Count;i++) {
                string text=plan.RecommendedHands[i]==0?"L":"R";Color color=Color.white;
                foreach(var p in plan.Pairs) {
                    if(Array.IndexOf(p.Recovery,i)>=0){text=(p.Completed?"EASY · ":"LATER · ")+text;color=p.Completed?new Color(.8f,.9f,1f):new Color(.55f,.57f,.55f,.45f);}
                    if(p.Preparation==i){color=new Color(.55f,.6f,.6f);}
                    if(p.A==i){
                        bool active=p==run.Motor.Challenge.Current;
                        text="A · "+text;
                        color=active?new Color(.8f,.7f,1f):new Color(.6f,.6f,.7f);
                        run.Holds[i].GetComponent<SuperVision.Climbing.HoldFeedbackController>().SetCourseAccent(active?ChallengeAccent:Color.Lerp(ChallengeAccent,Color.gray,.65f));
                    }
                    if(p.B==i){
                        bool active=p==run.Motor.Challenge.Current;
                        text=(p.Completed?"OK":active?"> B <":"B")+" · "+text+"\n"+p.DirectionLabel;
                        color=p.Completed?Color.green:active?Color.cyan:new Color(.6f,.6f,.7f);
                        run.Holds[i].GetComponent<SuperVision.Climbing.HoldFeedbackController>().SetCourseAccent(active||p.Completed?ChallengeAccent:Color.Lerp(ChallengeAccent,Color.gray,.65f));
                    }
                }
                if(run.Motor.Grips.Held(0)==i||run.Motor.Grips.Held(1)==i) {
                    float remaining=Mathf.Max(0,run.RuntimePullLimitFor(i)-run.Motor.Height);
                    text+="\n"+(remaining<=.001f?"END":"PULL · "+Mathf.CeilToInt(remaining*100)+"cm");
                    if(remaining<=.001f){
                        color=new Color(1,.8f,.3f);
                        if(!endpointReported[i]){endpointReported[i]=true;Debug.Log("[HoldEndpoint] hold="+i+" height="+run.Motor.Height+" limit="+run.RuntimePullLimitFor(i));}
                    }
                }
                if(labels==null)continue;
                labels[i].text=text;labels[i].color=color;
                labels[i].transform.position=run.Holds[i].transform.parent.TransformPoint(plan.positions[i])+Vector3.up*.08f;
                labels[i].transform.localScale=Vector3.one/run.Holds[i].transform.lossyScale.x;
                if(Camera.main!=null)labels[i].transform.rotation=Quaternion.LookRotation(labels[i].transform.position-Camera.main.transform.position,Vector3.up);
            }
        }
        void OnDestroy(){if(guideMaterial!=null)Destroy(guideMaterial);}
    }
}
#endif
