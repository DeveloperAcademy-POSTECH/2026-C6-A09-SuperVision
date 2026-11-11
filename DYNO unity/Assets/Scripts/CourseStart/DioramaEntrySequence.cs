#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using SuperVision.ExperimentalClimb;
using SuperVision.MountainMinimap;
using UnityEngine;

namespace SuperVision.CourseStart
{
    // Presentation-only bridge. Never scales the live climbing geometry, moves the camera,
    // or creates another minimap. Dispose restores the map even when preparation is cancelled.
    public sealed class DioramaEntrySequence : MonoBehaviour
    {
        public enum Stage { Arriving, WaitingForTouch, Flying, Shrinking, Growing, Revealing, Finished }
        public Stage CurrentStage { get; private set; }
        public bool Complete => CurrentStage == Stage.Finished;
        public float ProximityTurns { get; private set; }
        public Transform RockVisual => rock;
        public Vector3 TouchPoint => map != null ? map.transform.TransformPoint(map.ModelBounds.center) : Vector3.zero;
        public const float FlightSeconds = .85f, ShrinkSeconds = 1.15f, GrowthSeconds = 3.6f, HoldRevealSeconds = 2.4f;
        PlaceholderCourseView course;
        MountainMapPublisher publisher;
        MountainMapSceneView map;
        Transform rock, platform;
        Vector3 platformScale;
        Material rockMaterial;
        Vector3 finalMapPosition, finalMapScale, finalRockPosition, finalRockScale;
        Quaternion finalMapRotation, finalRockRotation, startMapRotation, flightRotation;
        Vector3 pedestalScale, pedestalPosition, pivot, miniatureBase, flightPosition, flightScale;
        float age, pulseAge, turnAge, touchGlow;
        bool turning, nearPreviously, disposed;
        readonly List<(Renderer renderer, Material[] original)> originals = new();
        readonly Dictionary<Material, Material> glowMaterials = new();
        readonly Dictionary<Material, Color> glowColors = new();

        public void Initialize(PlaceholderCourseView view, MountainMapPublisher maps, MountainMapSceneView sceneMap)
        {
            course=view; publisher=maps; map=sceneMap;
            course.Amplification?.SetDebugPresentation(false);
            if(map==null || course.Backdrop?.SurfaceMesh==null) throw new InvalidOperationException("Intro visuals are not ready");
            finalMapPosition=map.transform.position; finalMapRotation=map.transform.rotation; finalMapScale=map.transform.localScale;
            var wall=course.Backdrop.transform;
            finalRockPosition=wall.position; finalRockRotation=wall.rotation; finalRockScale=wall.lossyScale;
            var bounds=course.Backdrop.SurfaceMesh.bounds;
            pivot=new Vector3(0,course.Backdrop.FloorReference.y+.006f,FloatingDemoCourse.Depth);
            // Same mesh and surface material at both ends. A broad, low rock supports the model.
            float deskTop=-.52f;
            pedestalScale=new Vector3(1.20f/bounds.size.x,(deskTop-pivot.y)/(bounds.max.y-pivot.y),.78f/bounds.size.z);
            pedestalPosition=finalRockPosition+finalRockRotation*Vector3.Scale(pivot,finalRockScale-Vector3.Scale(finalRockScale,pedestalScale));
            rock=new GameObject("Intro rock — visual only").transform;
            rock.SetParent(transform,false);
            rock.gameObject.AddComponent<MeshFilter>().sharedMesh=course.Backdrop.SurfaceMesh;
            rockMaterial=new Material(course.Backdrop.GetComponent<MeshRenderer>().sharedMaterial);
            rockMaterial.SetFloat("_Reveal",1.1f);rockMaterial.SetFloat("_Opacity",0);rockMaterial.SetFloat("_ZWrite",0);
            rockMaterial.renderQueue=3000;
            rock.gameObject.AddComponent<MeshRenderer>().sharedMaterial=rockMaterial;
            rock.SetPositionAndRotation(pedestalPosition,finalRockRotation);
            rock.localScale=Vector3.Scale(finalRockScale,pedestalScale);
            miniatureBase=course.ClimbRun.transform.TransformPoint(new Vector3(0,deskTop+.006f,.59f));
            var platformPrefab=Resources.Load<GameObject>("DioramaRockPlatform");
            if(platformPrefab!=null)
            {
                platform=Instantiate(platformPrefab,transform).transform;
                platform.SetPositionAndRotation(miniatureBase-Vector3.up*.006f,finalRockRotation);
                // Use the footprint diagonal so the square diorama fits inside the round top.
                float footprint=new Vector2(map.ModelBounds.size.x*finalMapScale.x,map.ModelBounds.size.z*finalMapScale.z).magnitude*1.30f;
                platformScale=Vector3.one*Mathf.Max(.4f,footprint*1.18f);
                platform.localScale=platformScale*.001f;
                // Keep the original cliff growth mesh for the later handoff only.
                rock.gameObject.SetActive(false);
            }
            startMapRotation=finalRockRotation*Quaternion.Euler(0,180,0);
            foreach(var renderer in map.GetComponentsInChildren<Renderer>(true))
            {
                // Route and progress annotations retain their original colours and shaders.
                if(renderer.GetComponentInParent<DioramaMapAsset>()==null)continue;
                var original=renderer.sharedMaterials;
                originals.Add((renderer,original));
                var animated=new Material[original.Length];
                for(int i=0;i<original.Length;i++)
                {
                    var source=original[i];
                    if(!glowMaterials.TryGetValue(source,out var clone))
                    {
                        clone=new Material(source);glowMaterials.Add(source,clone);
                        if(clone.HasProperty("_BaseColor"))glowColors.Add(clone,clone.GetColor("_BaseColor"));
                    }
                    animated[i]=clone;
                }
                renderer.sharedMaterials=animated;
            }
            // The replacement pedestal stays in the entry sequence, just like the
            // original rock. Only the diorama turns and flies to its minimap pose.
            SetMiniature(0,0.001f);
            course.SetCliffReveal(0);course.SetHoldReveal(0);
            CurrentStage=Stage.Arriving;
        }

        void SetMiniature(float degrees,float size=1.30f)
        {
            var rotation=startMapRotation*Quaternion.Euler(0,degrees,0);
            var bottom=map.ModelBounds.center;bottom.y=map.ModelBounds.min.y;
            map.transform.localScale=finalMapScale*size;
            map.transform.SetPositionAndRotation(miniatureBase-rotation*Vector3.Scale(bottom,map.transform.localScale),rotation);
        }
        void Glow(float value)
        {
            foreach(var pair in glowColors)
                pair.Key.SetColor("_BaseColor",Color.Lerp(pair.Value,Color.Lerp(pair.Value,Color.white,.16f),value));
        }
        static bool Fresh(ClimbHandFrame hand,double now) => hand.tracked && now>=hand.sourceTime && now-hand.sourceTime<=.12;
        float Distance(ClimbHandFrame hand,double now)
        {
            if(!Fresh(hand,now))return float.PositiveInfinity;
            Vector3 local=map.transform.InverseTransformPoint(course.ClimbRun.transform.TransformPoint(hand.contact));
            var bounds=map.ModelBounds;
            // The model's stable bounds, not its pulsing colours or an oversized invisible button.
            return Vector3.Distance(map.transform.TransformPoint(bounds.ClosestPoint(local)),course.ClimbRun.transform.TransformPoint(hand.contact));
        }
        void Next(Stage next) {CurrentStage=next;age=0;}
        static float Ease(float t) {t=Mathf.Clamp01(t);return t*t*t*(t*(t*6-15)+10);}
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now,float dt)
        {
            if(disposed || Complete)return;
            dt=Mathf.Clamp(dt,0,.05f);age+=dt;pulseAge+=dt;
            if(CurrentStage==Stage.Arriving)
            {
                float t=Ease(age/.8f);
                course.SetFloorReveal(1);course.SetEnvironmentReveal(1);
                rockMaterial.SetFloat("_Opacity",t);
                if(platform!=null)platform.localScale=platformScale*Mathf.Max(.001f,t);
                SetMiniature(0,Mathf.Max(.001f,1.30f*Ease(Mathf.InverseLerp(.25f,.8f,age))));
                if(age>=.8f){rockMaterial.SetFloat("_ZWrite",1);rockMaterial.renderQueue=2000;Next(Stage.WaitingForTouch);}
                return;
            }
            if(CurrentStage==Stage.WaitingForTouch)
            {
                float distance=Mathf.Min(Distance(left,now),Distance(right,now));
                bool near=distance<=.18f;
                if(near && !nearPreviously && !turning){turning=true;turnAge=0;}
                nearPreviously=near;
                if(turning)
                {
                    turnAge+=dt;
                    ProximityTurns=Ease(turnAge/1.1f);
                    SetMiniature(360*ProximityTurns);
                    if(turnAge>=1.1f){turning=false;SetMiniature(0);}
                }
                touchGlow=.08f+.60f*(.5f-.5f*Mathf.Cos(pulseAge*Mathf.PI));
                Glow(touchGlow);
                if(distance<=.022f)
                {
                    flightPosition=map.transform.position;flightRotation=map.transform.rotation;flightScale=map.transform.localScale;
                    Next(Stage.Flying);
                }
                return;
            }
            if(CurrentStage==Stage.Flying)
            {
                float t=Ease(age/FlightSeconds);
                map.transform.SetPositionAndRotation(Vector3.Lerp(flightPosition,finalMapPosition,t)+Vector3.up*(.16f*Mathf.Sin(t*Mathf.PI)),
                    Quaternion.Slerp(flightRotation,finalMapRotation,t));
                map.transform.localScale=Vector3.Lerp(flightScale,finalMapScale,t);
                Glow(touchGlow*(1-t));
                if(age>=FlightSeconds)Next(Stage.Shrinking);
                return;
            }
            if(CurrentStage==Stage.Shrinking)
            {
                float t=Ease(age/ShrinkSeconds);
                SetRockScale(Vector3.Lerp(pedestalScale,Vector3.one*.004f,t));
                if(platform!=null)platform.localScale=platformScale*Mathf.Lerp(1,.004f,t);
                if(age>=ShrinkSeconds) {
                    if(platform!=null) {
                        platform.gameObject.SetActive(false);
                        rock.gameObject.SetActive(true);
                    }
                    Next(Stage.Growing);
                }
                return;
            }
            if(CurrentStage==Stage.Growing)
            {
                float t=Ease(Mathf.Max(0,age-.08f)/GrowthSeconds);
                SetRockScale(Vector3.Lerp(Vector3.one*.004f,Vector3.one,t));
                if(age>=GrowthSeconds+.08f)
                {
                    // Exact same mesh, transform and shader: the replacement occurs in one frame.
                    rock.SetPositionAndRotation(finalRockPosition,finalRockRotation);rock.localScale=finalRockScale;
                    course.Backdrop.SetIntroHoldReveal(0);course.SetCliffReveal(1);
                    rock.gameObject.SetActive(false);
                    Next(Stage.Revealing);
                }
                return;
            }
            if(CurrentStage==Stage.Revealing)
            {
                float t=Ease(age/HoldRevealSeconds);
                course.SetHoldReveal(t);course.Backdrop.SetIntroHoldReveal(t);
                if(age>=HoldRevealSeconds)
                {
                    course.SetReveal(1);
                    RestoreMap();Next(Stage.Finished);
                }
            }
        }
        void SetRockScale(Vector3 scale)
        {
            rock.localScale=Vector3.Scale(finalRockScale,scale);
            rock.SetPositionAndRotation(finalRockPosition+finalRockRotation*Vector3.Scale(pivot,finalRockScale-rock.localScale),finalRockRotation);
        }
        void RestoreMap()
        {
            foreach(var item in originals)if(item.renderer!=null)item.renderer.sharedMaterials=item.original;
            originals.Clear();
            foreach(var material in glowMaterials.Values)Destroy(material);
            glowMaterials.Clear();glowColors.Clear();
            if(map!=null){map.transform.SetPositionAndRotation(finalMapPosition,finalMapRotation);map.transform.localScale=finalMapScale;}
            publisher?.EndIntro();
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;RestoreMap();
            if(course!=null)course.Amplification?.SetDebugPresentation(true);
            if(course!=null && course.Backdrop!=null)course.Backdrop.SetIntroHoldReveal(1);
            if(rock!=null){rock.gameObject.SetActive(false);Destroy(rock.gameObject);}
            if(rockMaterial!=null)Destroy(rockMaterial);
            if(platform!=null){platform.gameObject.SetActive(false);Destroy(platform.gameObject);}
        }
        void OnDestroy()=>Dispose();
    }
}
#endif
