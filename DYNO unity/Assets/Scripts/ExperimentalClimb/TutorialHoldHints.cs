#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    [DefaultExecutionOrder(120)]
    public sealed class TutorialHoldHints : MonoBehaviour
    {
        const float MinimumReadTime=1.15f, FadeSeconds=.85f, OpenSeconds=.14f;
        static readonly string[] Lessons={"grab","pull","color","wait","jump","ledge"};
        int unlocked=-1, displayed=-1;
        ExperimentalClimbRun run;
        Transform panel;
        Material material;
        AudioSource hintSound;
        int next;
        string shown;
        float age, closing;
        public string DisplayedLesson => shown;

        void Start()
        {
            run=GetComponent<ExperimentalClimbRun>();
            panel=GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
            Destroy(panel.GetComponent<Collider>());
            hintSound=panel.gameObject.AddComponent<AudioSource>();
            hintSound.playOnAwake=false;
            hintSound.clip=Resources.Load<AudioClip>("ClimbingAudio/hint");
            hintSound.volume=.55f;
            panel.SetParent(run.MovingRoot,false);
            material=new Material(Resources.Load<Shader>("MinimapCallout"));
            panel.GetComponent<Renderer>().sharedMaterial=material;
            panel.gameObject.SetActive(false);
        }

        int CurrentLesson()
        {
            float climb=run.Motor.Height;
            if(run.Rope!=null || next>=run.Count-1 || climb>run.Layout.GoalHeight-.30f) return 5;
            if(run.Tutorial.Completed || climb>run.Wall.JumpHoldHeight+.35f) return 5;
            if(run.Tutorial.Grips.Held(0)>=0 && run.Tutorial.Grips.Held(1)>=0) return 4;
            if(next>=7 || climb>=1.55f) return 3;
            if(next>=3) return 2;
            return next>=1 ? 1 : 0;
        }

        void ShowLesson(int lesson,bool missed)
        {
            panel.gameObject.SetActive(true);
            hintSound.Play();
            displayed=lesson;
            shown=Lessons[displayed];
            var beside=LabelPosition(displayed,missed);
            age=closing=0;
            material.mainTexture=Resources.Load<Texture2D>("CourseHints/"+shown);
            panel.localPosition=beside;
        }

        Vector3 LabelPosition(int lesson,bool missed)
        {
            if(lesson>=3)
            {
                var bar=lesson==5 ? run.Wall.SummitHold : run.Wall.TutorialHold;
                var contact=bar.GetComponent<OrientedHoldContact>();
                var b=contact.LocalBounds;
                var center=run.MovingRoot.InverseTransformPoint(bar.FrontPoint(.5f));
                float bottom=float.PositiveInfinity;
                for(int i=0;i<8;i++) {
                    var corner=new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z);
                    bottom=Mathf.Min(bottom,run.MovingRoot.InverseTransformPoint(bar.transform.TransformPoint(corner)).y);
                }
                return new Vector3(center.x,bottom-.0425f,center.z-.025f);
            }
            int index=missed ? Mathf.Clamp(next-1,0,run.Count-1) : lesson==2 ? 3 : lesson;
            var hold=run.Layout[index].position;
            return new Vector3(hold.x+(hold.x<0 ? .20f : -.20f),hold.y,FloatingDemoCourse.Depth-.012f);
        }

        void LateUpdate()
        {
            if(run.IsPaused || !run.VisualsFitted) {panel.gameObject.SetActive(false);return;}
            next=Mathf.Max(next,1+Mathf.Max(run.Motor.Grips.Held(0),run.Motor.Grips.Held(1)));
            int current=CurrentLesson();
            unlocked=Mathf.Max(unlocked,current);
            // This instruction must be readable during charging, even if an older
            // lesson is still reading or fading out. Do not wait for full charge.
            if(current==4 && displayed<4) ShowLesson(4,false);
            bool expired=displayed<current || run.Rope!=null ||
                (displayed==2 && next>3) || (displayed==1 && next>1);
            if(shown==null && displayed<unlocked)
            {
                ShowLesson(displayed+1,displayed+1<current);
            }
            if(shown==null) {panel.gameObject.SetActive(false);return;}
            panel.gameObject.SetActive(true);
            age+=Time.unscaledDeltaTime;
            if((closing>0 || expired || displayed<unlocked) && age>=MinimumReadTime)
                closing=Mathf.Clamp01(closing+Time.unscaledDeltaTime/FadeSeconds);
            // Leave the lettering at reading size during the first half of the exit.
            float open=Mathf.SmoothStep(0,1,Mathf.Clamp01(age/OpenSeconds));
            float size=open*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.50f,1,closing)));
            panel.localScale=new Vector3(.008f+.26f*size,.008f+.037f*size,1);
            material.color=Color.Lerp(Color.white,Color.black,Mathf.SmoothStep(0,1,closing));
            if(closing>=1) {shown=null;panel.gameObject.SetActive(false);}
        }
        void OnDestroy(){if(material!=null) Destroy(material);}
    }
}
#endif
