#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    [DefaultExecutionOrder(120)]
    public sealed class TutorialHoldHints : MonoBehaviour
    {
        ExperimentalClimbRun run;
        Transform panel,anchor;
        Material material;
        int next;
        string shown;
        float size;
        void Start()
        {
            run=GetComponent<ExperimentalClimbRun>();
            panel=GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
            Destroy(panel.GetComponent<Collider>());
            panel.SetParent(transform,false);
            material=new Material(Resources.Load<Shader>("MinimapCallout"));
            panel.GetComponent<Renderer>().sharedMaterial=material;
            panel.gameObject.SetActive(false);
        }
        void LateUpdate()
        {
            if(run.IsPaused || run.Rope!=null || !run.VisualsFitted)
            {
                panel.gameObject.SetActive(false);
                return;
            }
            next=Mathf.Max(next,1+Mathf.Max(run.Motor.Grips.Held(0),run.Motor.Grips.Held(1)));
            Transform target;
            string key;
            if(next<7 && run.Motor.Height<1.55f)
            {
                target=run.Holds[next].transform;
                key=next==0 ? "grab" : next<3 ? "pull" : next%2==1 ? "blue" : "orange";
            }
            else if(!run.Tutorial.Completed && run.Motor.Height<FloatingDemoCourse.JumpDeck+.25f)
            {
                target=run.Wall.TutorialHold.transform;
                key=run.Tutorial.ChargeSeconds>=SummitTopOut.FullCharge ? "jump" : "wait";
            }
            else
            {
                bool summit=next>=run.Count || run.Motor.Height>run.Layout.GoalHeight-.26f;
                target=summit ? run.Wall.SummitHold.transform : run.Holds[Mathf.Clamp(Mathf.Max(next,10),0,run.Count-1)].transform;
                key=summit ? "ledge" : "pull";
            }
            if((target!=anchor || key!=shown) && size<=.01f)
            {
                anchor=target; shown=key; material.mainTexture=Resources.Load<Texture2D>("CourseHints/"+key);
            }
            bool current=target==anchor && key==shown;
            size=Mathf.MoveTowards(size,current ? 1 : 0,Time.unscaledDeltaTime*6);
            panel.gameObject.SetActive(true);
            var point=run.transform.InverseTransformPoint(anchor.position);
            point.x+=point.x<0 ? .19f : -.19f; point.y+=.045f;point.z-=.085f;
            panel.localPosition=point;
            panel.localScale=new Vector3(.009f+.30f*size,.009f+.044f*size,1);
            material.color=Color.Lerp(Color.black,Color.white,size);
        }
        void OnDestroy(){if(material!=null) Destroy(material);}
    }
}
#endif
