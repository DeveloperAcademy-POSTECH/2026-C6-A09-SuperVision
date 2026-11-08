#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    [DefaultExecutionOrder(120)]
    public sealed class TutorialHoldHints : MonoBehaviour
    {
        const float MinimumReadTime=1.15f, FadeSeconds=.85f, OpenSeconds=.14f;
        readonly HashSet<string> presented=new HashSet<string>();
        ExperimentalClimbRun run;
        Transform panel;
        Material material;
        int next;
        string shown;
        float age, closing;

        void Start()
        {
            run=GetComponent<ExperimentalClimbRun>();
            panel=GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
            Destroy(panel.GetComponent<Collider>());
            panel.SetParent(run.MovingRoot,false);
            material=new Material(Resources.Load<Shader>("MinimapCallout"));
            panel.GetComponent<Renderer>().sharedMaterial=material;
            panel.gameObject.SetActive(false);
        }

        string CurrentLesson(out Vector2 beside)
        {
            beside=default;
            if(run.Rope!=null) return null;
            float climb=run.Motor.Height;
            if(next>=run.Count-1 || climb>run.Layout.GoalHeight-.30f)
            {
                beside=new Vector2(.44f,run.Wall.SummitHeight-.08f);
                return "ledge";
            }
            if(next>=7 || climb>=1.55f)
            {
                if(run.Tutorial.Completed || climb>FloatingDemoCourse.JumpDeck+.25f) return null;
                beside=new Vector2(.44f,FloatingDemoCourse.JumpDeck-.08f);
                return run.Tutorial.ChargeSeconds>=SummitTopOut.FullCharge ? "jump" : "wait";
            }
            if(next>3) return null;
            var hold=run.Layout[next].position;
            beside=new Vector2(hold.x+(hold.x<0 ? .20f : -.20f),hold.y);
            switch(next)
            {
                case 0: return "grab";
                case 1: return "pull";
                case 3: return "color";
                default: return null;
            }
        }

        void LateUpdate()
        {
            if(run.IsPaused || !run.VisualsFitted) {panel.gameObject.SetActive(false);return;}
            next=Mathf.Max(next,1+Mathf.Max(run.Motor.Grips.Held(0),run.Motor.Grips.Held(1)));
            string desired=CurrentLesson(out Vector2 beside);
            if(shown==null && desired!=null && presented.Add(desired))
            {
                shown=desired;
                age=closing=0;
                material.mainTexture=Resources.Load<Texture2D>("CourseHints/"+shown);
                panel.localPosition=new Vector3(beside.x,beside.y,FloatingDemoCourse.Depth-.012f);
            }
            if(shown==null) {panel.gameObject.SetActive(false);return;}
            panel.gameObject.SetActive(true);
            age+=Time.unscaledDeltaTime;
            if((closing>0 || desired!=shown) && age>=MinimumReadTime)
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
