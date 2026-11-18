#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using SuperVision.MountainMinimap;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperVision.CourseStart
{
    // Entry-only visuals. Neither the highlight nor the label has a contact collider.
    public sealed class DioramaEntryPresentation : MonoBehaviour
    {
        public const float HelpDelay=5f, HelpFadeSeconds=.6f, PulseSeconds=3f, IdleDelay=1f;
        public float HelpOpacity { get; private set; }
        public float PulseStrength { get; private set; }
        public bool IsPulsing { get; private set; }
        AudioSource departureAudio;
        public void PlayDepartureSound() => departureAudio.Play();
        DioramaFloatingHum pulseClock;
        public void BindPulseClock(DioramaFloatingHum sound) { pulseClock=sound; }
        public static float PulseAtSeconds(float seconds) =>
            .5f-.5f*Mathf.Cos(seconds*Mathf.PI*2/PulseSeconds);
        MountainMapSceneView map;
        Transform help,outline;
        Material helpMaterial,edgeMaterial;
        float idleSeconds,pulseAge,pulseVelocity;
        bool disposed;
        // A single bright white silhouette; no translucent outer halo.
        // Opacity, pulse timing and outline widths still use the original curves below.
        public const float GlowBrightness=3f;
        public static Color GlowColor => new Color(GlowBrightness,GlowBrightness,GlowBrightness,1f);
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
            departureAudio = map.gameObject.AddComponent<AudioSource>();
            departureAudio.playOnAwake = false;
            departureAudio.clip = Resources.Load<AudioClip>("ClimbingAudio/DioramaTouch");
            departureAudio.spatialBlend = .45f;
            departureAudio.volume = .55f;
            var mesh=Resources.Load<Mesh>("DioramaEntryOutline");
            var shader=Resources.Load<Shader>("DioramaEntryOutline");
            if(mesh==null || shader==null)throw new System.InvalidOperationException("Diorama entry outline assets missing");
            outline=new GameObject("Entry outline only").transform;
            outline.SetParent(map.transform,false);
            edgeMaterial=new Material(shader);
            edgeMaterial.renderQueue=2991;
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
            // Keep the proximity argument for existing entry/checkpoint callers.
            // A nearby hand must not reset or dim the pulse; only leaving touch-waiting does.
            idleSeconds=waiting ? idleSeconds+dt : 0;
            IsPulsing=waiting && idleSeconds>IdleDelay;
            if(IsPulsing)pulseAge+=Mathf.Min(dt,idleSeconds-IdleDelay);
            else pulseAge=0;
            float phaseSeconds=pulseClock!=null && pulseClock.HasPulseClock ? pulseClock.PlaybackSeconds : pulseAge;
            float target=IsPulsing ? PulseAtSeconds(phaseSeconds) : 0;
            // Keep brightness and its velocity continuous when touch-waiting ends.
            // The breathing phase stops immediately; the remaining light eases out.
            // Do not SmoothDamp the live pulse: that would delay the light's peak behind the audio.
            if(dt>0) {
                if(IsPulsing){PulseStrength=target;pulseVelocity=0;}
                else PulseStrength=Mathf.SmoothDamp(PulseStrength,0,ref pulseVelocity,.18f,Mathf.Infinity,dt);
            }
            if(!IsPulsing && PulseStrength<.0001f) {PulseStrength=0;pulseVelocity=0;}
            outline.gameObject.SetActive(PulseStrength>.0001f);
            var glow=GlowColor;
            edgeMaterial.SetColor("_Color",new Color(glow.r,glow.g,glow.b,.90f*PulseStrength));
            edgeMaterial.SetFloat("_Width",Mathf.Lerp(.0012f,.0025f,PulseStrength));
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
            Release(departureAudio);
            departureAudio=null;
            if(disposed)return;
            disposed=true;
            SetWaiting(false);
            if(outline!=null)outline.gameObject.SetActive(false);
            if(outline!=null)Release(outline.gameObject);
            if(help!=null)Release(help.gameObject);
            if(helpMaterial!=null)Release(helpMaterial);
            if(edgeMaterial!=null)Release(edgeMaterial);
        }
        void OnDestroy()=>Dispose();
    }
}
#endif
