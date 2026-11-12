#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using SuperVision.ExperimentalClimb;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.CourseStart
{
    // Visual footing only. Never participates in contacts, locomotion or measurement.
    [DefaultExecutionOrder(150)]
    public sealed class UserFootplate : MonoBehaviour
    {
        public float fadeSeconds=.6f;
        public float Opacity {get;private set;}=1;
        ExperimentalClimbRun run;
        readonly List<Material> materials=new List<Material>();
        readonly List<Color> colors=new List<Color>();
        Renderer[] renderers;
        public void Bind(ExperimentalClimbRun value){run=value;}
        public void Initialize(Transform courseRoot,Vector3 headAtEntry,float floorY,Quaternion forward,float width,float surfaceOffset){
            transform.SetParent(courseRoot,false);
            transform.SetPositionAndRotation(new Vector3(headAtEntry.x,floorY+surfaceOffset,headAtEntry.z),forward);
            transform.localScale=Vector3.one*Mathf.Clamp(width,.5f,3f);
            renderers=GetComponentsInChildren<Renderer>(true);
            foreach(var r in renderers){
                var clones=r.sharedMaterials;
                for(int i=0;i<clones.Length;i++){
                    var m=new Material(clones[i]);clones[i]=m;materials.Add(m);
                    colors.Add(m.GetColor("_BaseColor"));
                    // Clone, preserving the supplied wood/normal textures; never modify the asset.
                    m.SetFloat("_Surface",1);m.SetFloat("_Blend",0);
                    m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_SrcBlendAlpha",(float)BlendMode.One);m.SetFloat("_DstBlendAlpha",(float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite",0);m.SetOverrideTag("RenderType","Transparent");
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.SetShaderPassEnabled("ShadowCaster",false);m.renderQueue=(int)RenderQueue.Transparent;
                }
                r.sharedMaterials=clones;r.shadowCastingMode=ShadowCastingMode.Off;
            }
            SetVisible(false);
        }
        public void SetVisible(bool visible){gameObject.SetActive(visible);}
        public static bool LandingPhase(SummitTopOut.Stage phase) => phase==SummitTopOut.Stage.Pulling ||
            phase==SummitTopOut.Stage.Automatic || phase==SummitTopOut.Stage.Jumping || phase==SummitTopOut.Stage.Landed;
        public static bool HideForRun(ExperimentalClimbRun value){
            if(value==null)return false;
            var rope=value.Rope;
            if(rope!=null){
                switch(rope.Phase){
                    case DemoRopeTraverse.Stage.Climb:return false;
                    case DemoRopeTraverse.Stage.Main:return HideForRun(rope.MainRun);
                    case DemoRopeTraverse.Stage.ApproachStone:return rope.StoneRun==null || !rope.StoneRun.HasGrabbed || HideForRun(rope.StoneRun);
                    default:return true; // Standing/resting/landing, before the next ascent.
                }
            }
            if(value.Summit!=null)return LandingPhase(value.Summit.Phase);
            if(value.Tutorial!=null){
                if(value.Tutorial.Completed)return !value.HasGrabbed;
                return LandingPhase(value.Tutorial.Phase);
            }
            return false;
        }
        public void StepPresentation(bool landing,float dt){
            Opacity=Mathf.MoveTowards(Opacity,landing?0:1,Mathf.Max(0,dt)/Mathf.Max(.01f,fadeSeconds));
            for(int i=0;i<materials.Count;i++){var c=colors[i];c.a*=Opacity;materials[i].SetColor("_BaseColor",c);}
            if(renderers!=null)foreach(var r in renderers)r.enabled=Opacity>.001f;
        }
        void LateUpdate(){if(run!=null && !run.IsPaused)StepPresentation(HideForRun(run),Time.unscaledDeltaTime);}
        void OnDestroy(){foreach(var m in materials)if(m!=null)Destroy(m);}
    }
}
#endif
