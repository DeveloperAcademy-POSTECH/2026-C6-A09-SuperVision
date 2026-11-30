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
        const float PanelWidth=.268f, PanelHeight=.045f;
        Mesh flatPanel, rockPanel;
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
            flatPanel=panel.GetComponent<MeshFilter>().sharedMesh;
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
            material.mainTexture=SuperVision.CourseStart.DynoInterfaceLanguage.CourseHint(shown);
            panel.localPosition=beside;
            var filter=panel.GetComponent<MeshFilter>();
            filter.sharedMesh=flatPanel;
            if(rockPanel!=null) Destroy(rockPanel);
            rockPanel=null;
            if(lesson>=3 && run.Wall.SurfaceMesh!=null)
                FitToRock(beside,filter);
        }

        // Sample the visible rock under the entire label, including its ends.
        void FitToRock(Vector3 anchor, MeshFilter filter)
        {
            const int columns=16, rows=4;
            var wall=run.Wall;
            var probeObject=new GameObject("Tutorial label surface probe");
            probeObject.transform.SetParent(wall.transform,false);
            var probe=probeObject.AddComponent<MeshCollider>();
            probe.sharedMesh=wall.SurfaceMesh;
            Physics.SyncTransforms();
            var vertices=new Vector3[(columns+1)*(rows+1)];
            var uv=new Vector2[vertices.Length];
            try {
                // A label near a ledge may need to move down to find solid backing.
                for(int attempt=0;attempt<30;attempt++) {
                    var center=anchor-Vector3.up*(attempt*.01f);
                    bool covered=true;
                    for(int y=0;y<=rows && covered;y++) for(int x=0;x<=columns;x++) {
                        int index=y*(columns+1)+x;
                        uv[index]=new Vector2((float)x/columns,(float)y/rows);
                        var point=center+new Vector3((uv[index].x-.5f)*PanelWidth,
                            (uv[index].y-.5f)*PanelHeight,0);
                        var forward=run.MovingRoot.forward;
                        var ray=new Ray(run.MovingRoot.TransformPoint(point)-forward*2,forward);
                        if(!probe.Raycast(ray,out var hit,4)) { covered=false;break; }
                        vertices[index]=run.MovingRoot.InverseTransformPoint(hit.point-forward*.002f)-center;
                    }
                    if(!covered)continue;
                    int[] triangles=new int[columns*rows*6];
                    int t=0;
                    for(int y=0;y<rows;y++) for(int x=0;x<columns;x++) {
                        int a=y*(columns+1)+x,b=a+columns+1;
                        triangles[t++]=a;triangles[t++]=b;triangles[t++]=a+1;
                        triangles[t++]=a+1;triangles[t++]=b;triangles[t++]=b+1;
                    }
                    rockPanel=new Mesh {name="Tutorial text on rock",vertices=vertices,uv=uv,triangles=triangles};
                    rockPanel.RecalculateBounds();
                    filter.sharedMesh=rockPanel;
                    panel.localPosition=center;
                    panel.localScale=Vector3.one;
                    return;
                }
            } finally { probe.enabled=false;Destroy(probeObject); }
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
            if(rockPanel==null) panel.localScale=new Vector3(.008f+.26f*size,.008f+.037f*size,1);
            material.color=Color.Lerp(Color.white,Color.black,Mathf.SmoothStep(0,1,closing));
            if(rockPanel!=null) {
                var color=material.color;color.a=size;material.color=color;
            }
            if(closing>=1) {shown=null;panel.gameObject.SetActive(false);}
        }
        void OnDestroy(){if(rockPanel!=null)Destroy(rockPanel);if(material!=null) Destroy(material);}
    }
}
#endif
