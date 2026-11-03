#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Text;
using System.IO;
using UnityEngine;
namespace SuperVision.ExperimentalClimb {
    public static class PersonalizedExperiment {
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float RC_PersonalizedSetting(int setting);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_PersonalizedReadWorkspace(byte[] buffer,int capacity);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_PersonalizedStatus(string text);
#endif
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
        public static float EndHeight {
            get {
#if UNITY_VISIONOS && !UNITY_EDITOR
                return -RC_PersonalizedSetting(2);
#else
                return -.4f;
#endif
            }
        }
        public static string ReadWorkspace() {
#if UNITY_VISIONOS && !UNITY_EDITOR
            var buffer=new byte[4*1024*1024];int size=RC_PersonalizedReadWorkspace(buffer,buffer.Length);
            if(size>0)return Encoding.UTF8.GetString(buffer,0,size);
#endif
            throw new InvalidOperationException("저장된 실측 자료가 없습니다. 양손 측정 후 다시 시작해 주세요.");
        }
        static string lastStatus;
        public static void Status(string message) {
            if(lastStatus==message)return;lastStatus=message;
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_PersonalizedStatus(message);
#endif
        }
    }
    // Fixed head/yaw registration preview. User explicitly confirms the seated reference each visit.
    public sealed class PersonalizationGuide : MonoBehaviour {
        Transform line;
        Material material;
        public static PersonalizationGuide Create(Pose pose,Material source) {
            var root=new GameObject("Personalized endpoint guide");root.transform.SetPositionAndRotation(pose.position,pose.rotation);
            var guide=root.AddComponent<PersonalizationGuide>();
            var marker=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(marker.GetComponent<Collider>());
            marker.transform.SetParent(root.transform,false);marker.transform.localScale=new Vector3(.8f,.006f,.006f);
            guide.line=marker.transform;guide.material=new Material(source){color=Color.cyan};marker.GetComponent<Renderer>().material=guide.material;return guide;
        }
        void Update(){line.localPosition=new Vector3(0,PersonalizedExperiment.EndHeight,.65f);}
        void OnDestroy(){if(material!=null)Destroy(material);}
    }
    // Labels are separate from teammate-owned feedback/eligibility. L/R is only a recommendation.
    public sealed class ChallengePresentation : MonoBehaviour {
        ExperimentalClimbRun run;
        PersonalizedCourse plan;
        TextMesh[] labels;
        static readonly Color ChallengeAccent = new Color(.55f,.38f,.95f,1f);
        [Serializable] sealed class Snapshot {
            public string sessionID,attemptID,frameID,generatedAt,registration="userConfirmedHeadYawRebase";
            public bool synthetic;public int seed;public float endHeight;
            public Vector3[] contacts;public int[] recommendedHands;public float[] arrivalHeights;
        }
        [Serializable] sealed class Acquisition {
            public int hold,hand;public float height;public double time;
            public bool amplificationRequested,amplificationEffective,syntheticInput;
            public Vector3 realWrist,virtualContact;
            public float gain;
        }
        string eventPath;
        public void Initialize(ExperimentalClimbRun value,PersonalizedCourse course) {
            run=value;plan=course;labels=new TextMesh[run.Count];
            foreach(var pair in plan.Pairs) {
                run.Holds[pair.A].GetComponent<SuperVision.Climbing.HoldFeedbackController>().SetCourseAccent(ChallengeAccent);
                run.Holds[pair.B].GetComponent<SuperVision.Climbing.HoldFeedbackController>().SetCourseAccent(ChallengeAccent);
            }
            try {
                var folder=Path.Combine(Application.persistentDataPath,"PersonalizedCourses");Directory.CreateDirectory(folder);
                var id=DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff");
                File.WriteAllText(Path.Combine(folder,id+"-plan.json"),JsonUtility.ToJson(new Snapshot {
                    sessionID=plan.Input.sessionID,attemptID=plan.Input.attemptID,frameID=plan.Input.frame.id,generatedAt=plan.Input.generatedAt,
                    synthetic=plan.Input.isSynthetic,seed=plan.Seed,endHeight=plan.EndHeight,contacts=plan.positions.ToArray(),recommendedHands=plan.RecommendedHands.ToArray(),arrivalHeights=plan.ArrivalHeights.ToArray()
                },true));
                eventPath=Path.Combine(folder,id+"-events.jsonl");
                run.Motor.Challenge.Acquired+=(hold,hand)=>{
                    var amp=run.GetComponent<SuperVision.ReachAmplification.ReachAmplificationLink>();
                    var frame=run.LatestHand(hand);
                    try{File.AppendAllText(eventPath,JsonUtility.ToJson(new Acquisition{hold=hold,hand=hand,height=run.Motor.Height,time=Time.realtimeSinceStartupAsDouble,amplificationRequested=PersonalizedExperiment.AmplificationEnabled,amplificationEffective=amp!=null&&amp.Effective&&amp.PareticHand==hand,realWrist=frame.wrist,virtualContact=frame.contact,gain=amp!=null&&amp.PareticHand==hand?amp.Gain:1,syntheticInput=plan.Input.isSynthetic||run.UsedSimulatedInput})+"\n");}
                    catch(IOException error){Debug.LogWarning("Personalized event not saved: "+error.Message);}
                };
            } catch(IOException error){Debug.LogWarning("Personalized plan not saved: "+error.Message);}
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
            for(int i=0;i<labels.Length;i++) {
                string text=plan.RecommendedHands[i]==0?"L":"R";Color color=Color.white;
                foreach(var p in plan.Pairs) {
                    if(p.A==i){text="A · "+text;color=Color.cyan;}
                    if(p.B==i){text=(p.Completed?"OK": "B")+" · "+text;color=p.Completed?Color.green:Color.cyan;
                        if(!p.Completed&&run.Motor.Height>=p.Cap-.005f){text="> "+text+" <";color=Color.Lerp(Color.cyan,Color.white,.5f+.5f*Mathf.Sin(Time.unscaledTime*4));}}
                }
                labels[i].text=text;labels[i].color=color;
                labels[i].transform.position=run.Holds[i].transform.parent.TransformPoint(plan.positions[i])+Vector3.up*.08f;
                labels[i].transform.localScale=Vector3.one/run.Holds[i].transform.lossyScale.x;
                if(Camera.main!=null)labels[i].transform.rotation=Quaternion.LookRotation(labels[i].transform.position-Camera.main.transform.position,Vector3.up);
            }
        }
    }
}
#endif
