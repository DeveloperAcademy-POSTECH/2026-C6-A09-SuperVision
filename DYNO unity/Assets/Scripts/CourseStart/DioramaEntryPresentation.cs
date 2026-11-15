#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using SuperVision.MountainMinimap;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperVision.CourseStart
{
    // Entry-only visuals. Neither the highlight nor the label has a contact collider.
    public sealed class DioramaEntryPresentation : MonoBehaviour
    {
        public const float HelpDelay=5f, HelpFadeSeconds=.6f, PulseSeconds=1.5f, IdleDelay=1f;
        public float HelpOpacity { get; private set; }
        public float PulseStrength { get; private set; }
        public bool IsPulsing { get; private set; }
        MountainMapSceneView map;
        Transform help,outline;
        Material helpMaterial,edgeMaterial,haloMaterial;
        float idleSeconds,pulseAge,pulseVelocity;
        float outlineOpacity,outlineVelocity;
        bool disposed;
        // Solid white core; only the soft outer halo breathes during idle.
        public static Color GlowColor => Color.white;
        // The same fixture can be verified in Edit Mode without delayed-destruction errors.
        static void Release(UnityEngine.Object value){
            if(value==null)return;
#if UNITY_EDITOR
            if(!Application.isPlaying){DestroyImmediate(value);return;}
#endif
            Destroy(value);
        }

        public void Initialize(MountainMapSceneView sceneMap)
        {
            map=sceneMap;
            var mesh=Resources.Load<Mesh>("DioramaEntryOutline");
            var shader=Resources.Load<Shader>("DioramaEntryOutline");
            if(mesh==null || shader==null)throw new System.InvalidOperationException("Diorama entry outline assets missing");
            outline=new GameObject("Entry outline only").transform;
            outline.SetParent(map.transform,false);
            haloMaterial=new Material(shader);
            edgeMaterial=new Material(shader);
            haloMaterial.renderQueue=2990;
            edgeMaterial.renderQueue=2991;
            AddOutline(mesh,haloMaterial,"Soft outer light");
            AddOutline(mesh,edgeMaterial,"Bright silhouette");
            outline.gameObject.SetActive(false);

            help=GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
            help.name="Diorama touch help";
            var collider=help.GetComponent<Collider>();collider.enabled=false;Release(collider);
            help.SetParent(transform,false);
            help.localScale=new Vector3(.32f,.0512f,1);
            helpMaterial=new Material(Resources.Load<Shader>("MinimapCallout")) {
                mainTexture=Resources.Load<Texture2D>("CourseHints/diorama-touch")
            };
            ConfigureRenderer(help.GetComponent<MeshRenderer>(),helpMaterial);
            SetWaiting(false);
        }

        void AddOutline(Mesh mesh,Material material,string label)
        {
            var layer=new GameObject(label);
            layer.transform.SetParent(outline,false);
            layer.AddComponent<MeshFilter>().sharedMesh=mesh;
            ConfigureRenderer(layer.AddComponent<MeshRenderer>(),material);
        }
        static void ConfigureRenderer(MeshRenderer renderer,Material material)
        {
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }
        public void SetWaiting(bool waiting)
        {
            if(!waiting) {
                idleSeconds=0;IsPulsing=false;
                HelpOpacity=0;
                if(help!=null)help.gameObject.SetActive(false);
            }
        }
        public void Step(float waitingAge,float deltaTime,bool waiting,bool interacting)
        {
            if(disposed)return;
            float dt=Mathf.Max(0,deltaTime);
            idleSeconds=waiting && !interacting ? idleSeconds+dt : 0;
            IsPulsing=waiting && !interacting && idleSeconds>IdleDelay;
            if(IsPulsing)pulseAge+=Mathf.Min(dt,idleSeconds-IdleDelay);
            else pulseAge=0;
            float target=IsPulsing ? .5f-.5f*Mathf.Cos(pulseAge*Mathf.PI*2/PulseSeconds) : 0;
            // Keep brightness and its velocity continuous when a hand interrupts.
            // The breathing phase stops immediately; the remaining light eases out.
            if(dt>0)PulseStrength=Mathf.SmoothDamp(PulseStrength,target,ref pulseVelocity,.18f,Mathf.Infinity,dt);
            if(!IsPulsing && PulseStrength<.0001f) {PulseStrength=0;pulseVelocity=0;}
            // Core visibility follows interaction, not the breathing pulse. Once revealed,
            // alpha=1 prevents the grass colour from bleeding into the white silhouette.
            if(dt>0)outlineOpacity=Mathf.SmoothDamp(outlineOpacity,IsPulsing?1:0,ref outlineVelocity,.18f,Mathf.Infinity,dt);
            if(IsPulsing && outlineOpacity>.9999f){outlineOpacity=1;outlineVelocity=0;}
            if(!IsPulsing && outlineOpacity<.0001f){outlineOpacity=0;outlineVelocity=0;}
            outline.gameObject.SetActive(outlineOpacity>.0001f || PulseStrength>.0001f);
            var glow=GlowColor;
            edgeMaterial.SetColor("_Color",new Color(glow.r,glow.g,glow.b,outlineOpacity));
            haloMaterial.SetColor("_Color",new Color(glow.r,glow.g,glow.b,.18f*PulseStrength));
            edgeMaterial.SetFloat("_Width",.0025f);
            haloMaterial.SetFloat("_Width",Mathf.Lerp(.003f,.005f,PulseStrength));
            if(!waiting) {SetWaiting(false);return;}
            HelpOpacity=Mathf.SmoothStep(0,1,Mathf.Clamp01((waitingAge-HelpDelay)/HelpFadeSeconds));
            help.gameObject.SetActive(HelpOpacity>0);
            if(HelpOpacity<=0)return;
            helpMaterial.color=new Color(1,1,1,HelpOpacity);
            var bounds=map.ModelBounds;
            help.position=map.transform.TransformPoint(new Vector3(bounds.center.x,bounds.max.y,bounds.center.z))+Vector3.up*.06f;
            var head=Camera.main;
            if(head!=null) {
                var direction=help.position-head.transform.position;
                if(direction.sqrMagnitude>.0001f) {
                    help.position-=direction.normalized*.025f;
                    help.rotation=Quaternion.LookRotation(direction,Vector3.up);
                }
            }
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            SetWaiting(false);
            if(outline!=null)outline.gameObject.SetActive(false);
            if(outline!=null)Release(outline.gameObject);
            if(help!=null)Release(help.gameObject);
            if(helpMaterial!=null)Release(helpMaterial);
            if(edgeMaterial!=null)Release(edgeMaterial);
            if(haloMaterial!=null)Release(haloMaterial);
        }
        void OnDestroy()=>Dispose();
    }
}
#endif
