#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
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
        public bool IsSpinning => turning;
        public Transform RockVisual => rock;
        public Vector3 TouchPoint => map != null ? map.transform.TransformPoint(map.ModelBounds.center) : Vector3.zero;
        public const float FlightSeconds = .85f, ShrinkSeconds = 1.15f, GrowthSeconds = 3.6f, HoldRevealSeconds = 2.4f;
        public const float PresentationDistance = .40f;
        // HMD-relative estimate, not a tracked anatomical chest position.
        public const float EstimatedChestDrop = .35f;
        const float GrowthDelaySeconds = .08f;
        // Align the end of the main rumble with the summit. The clip has a one-second tail.
        const float RockSoundStartAge = ShrinkSeconds + GrowthDelaySeconds + GrowthSeconds - 4f;
        AudioSource rockRiseAudio;
        PlaceholderCourseView course;
        MountainMapPublisher publisher;
        MountainMapSceneView map;
        Transform rock;
        Material rockMaterial;
        Vector3 finalMapPosition, finalMapScale, finalRockPosition, finalRockScale;
        Quaternion finalMapRotation, finalRockRotation, startMapRotation, flightRotation;
        Vector3 pedestalScale, pedestalPosition, pivot, miniatureBase, flightPosition, flightScale;
        public float floatAmplitude = .012f, floatPeriodSeconds = 2.8f;
        public float gazeConeDegrees = 12f, gazeDwellSeconds = .35f, gazeRepeatPauseSeconds = 1.5f;
        float emergenceDepth;
        float age, turnAge, floatingAge, lookingAge, gazeRepeatRemaining;
        bool turning, handNearPreviously, departurePending, disposed;
        float departureAt;
        public bool DeparturePending => departurePending;
        DioramaEntryPresentation presentation;
        DioramaFloatingHum hum;

        public void Initialize(PlaceholderCourseView view, MountainMapPublisher maps, MountainMapSceneView sceneMap)
        {
            course=view; publisher=maps;
            course.Amplification?.SetDebugPresentation(false);
            if(sceneMap==null || course.Backdrop?.SurfaceMesh==null) throw new InvalidOperationException("Intro visuals are not ready");
            map=sceneMap;
            finalMapPosition=map.transform.position; finalMapRotation=map.transform.rotation; finalMapScale=map.transform.localScale;
            var wall=course.Backdrop.transform;
            finalRockPosition=wall.position; finalRockRotation=wall.rotation; finalRockScale=wall.lossyScale;
            var bounds=course.Backdrop.SurfaceMesh.bounds;
            pivot=new Vector3(0,course.Backdrop.FloorReference.y+.006f,FloatingDemoCourse.Depth);
            // Keep the cliff growth mesh hidden until the floating miniature has flown away.
            float deskTop=-.52f;
            pedestalScale=new Vector3(1.20f/bounds.size.x,(deskTop-pivot.y)/(bounds.max.y-pivot.y),.78f/bounds.size.z);
            pedestalPosition=finalRockPosition+finalRockRotation*Vector3.Scale(pivot,finalRockScale-Vector3.Scale(finalRockScale,pedestalScale));
            rock=new GameObject("Intro rock — visual only").transform;
            rock.SetParent(transform,false);
            rock.gameObject.AddComponent<MeshFilter>().sharedMesh=course.Backdrop.SurfaceMesh;
            rockMaterial=new Material(course.Backdrop.GetComponent<MeshRenderer>().sharedMaterial);
            rockMaterial.SetFloat("_Reveal",1.1f);rockMaterial.SetFloat("_Opacity",0);rockMaterial.SetFloat("_ZWrite",0);
            rockMaterial.renderQueue=3000;
            var rockRenderer=rock.gameObject.AddComponent<MeshRenderer>();
            rockRenderer.sharedMaterial=rockMaterial;
            FloatingRockLibrary.ApplyTutorialTiling(rockRenderer);
            // The visual uses the new clipped mesh, starts half-size below ground,
            // and hands over to the unchanged live geometry only at full size.
            emergenceDepth=Mathf.Max(.1f,(bounds.max.y-pivot.y)*finalRockScale.y*.5f)+.03f;
            rockMaterial.SetFloat("_IntroGroundY",(finalRockPosition+finalRockRotation*Vector3.Scale(pivot,finalRockScale)).y);
            rock.SetPositionAndRotation(pedestalPosition,finalRockRotation);
            rock.localScale=Vector3.Scale(finalRockScale,pedestalScale);
            rock.gameObject.SetActive(false);
            miniatureBase=course.ClimbRun.transform.TransformPoint(new Vector3(0,-EstimatedChestDrop,PresentationDistance));
            startMapRotation=finalRockRotation*Quaternion.Euler(0,180,0);
            presentation=gameObject.AddComponent<DioramaEntryPresentation>();
            presentation.Initialize(map);
            var sound=new GameObject("Diorama floating hum");sound.transform.SetParent(transform,false);
            hum=sound.AddComponent<DioramaFloatingHum>();hum.Initialize(map.transform);presentation.BindPulseClock(hum);
            var rockSound = new GameObject("Tutorial rock rise");
            rockSound.transform.SetParent(transform, false);
            rockSound.transform.position = wall.TransformPoint(pivot);
            rockRiseAudio = rockSound.AddComponent<AudioSource>();
            rockRiseAudio.spatialBlend = 1f;
            rockRiseAudio.dopplerLevel = 0f;
            rockRiseAudio.minDistance = 2f;
            rockRiseAudio.maxDistance = 12f;
            rockRiseAudio.playOnAwake = false;
            rockRiseAudio.clip = Resources.Load<AudioClip>("ClimbingAudio/TutorialRockRise");
            SetMiniature(0,0.001f);
            course.SetCliffReveal(0);course.SetHoldReveal(0);
            CurrentStage=Stage.Arriving;
        }

        void SetMiniature(float degrees,float size=1.30f)
        {
            var rotation=startMapRotation*Quaternion.Euler(0,degrees,0);
            // Position the model's center at estimated chest height, independent of its size.
            var center=map.ModelBounds.center;
            map.transform.localScale=finalMapScale*size;
            map.transform.SetPositionAndRotation(miniatureBase+Vector3.up*FloatingOffset(floatingAge,floatAmplitude,floatPeriodSeconds)-rotation*Vector3.Scale(center,map.transform.localScale),rotation);
        }
        public static float FloatingOffset(float seconds,float amplitude,float period) =>
            Mathf.Max(0,amplitude)*Mathf.Sin(Mathf.Max(0,seconds)*Mathf.PI*2/Mathf.Max(.1f,period));
        // Nearest future crest/trough of the sine bob: vertical velocity is zero there.
        public static float NextFloatingBoundary(float seconds,float period){
            float p=Mathf.Max(.1f,period), first=p*.25f, half=p*.5f;
            float next=seconds<first ? first : first+(Mathf.Floor((seconds-first)/half)+1)*half;
            return next<=seconds ? next+half : next;
        }
        // Head-facing proxy only: visionOS does not expose continuous eye gaze.
        public static bool FacingPoint(Vector3 origin,Vector3 forward,Vector3 target,float coneDegrees) {
            var direction=target-origin;
            return direction.sqrMagnitude>.0001f && forward.sqrMagnitude>.0001f &&
                Vector3.Angle(forward,direction)<=Mathf.Clamp(coneDegrees,1,45);
        }
        static bool Fresh(ClimbHandFrame hand,double now) => hand.tracked && now>=hand.sourceTime && now-hand.sourceTime<=.12;
        float Distance(ClimbHandFrame hand,double now)
        {
            return DistanceToModel(hand,now,course.ClimbRun.transform,map);
        }
        public static float DistanceToModel(ClimbHandFrame hand,double now,Transform handSpace,MountainMapSceneView sceneMap)
        {
            if(!Fresh(hand,now) || sceneMap==null)return float.PositiveInfinity;
            Vector3 world=handSpace.TransformPoint(hand.contact);
            Vector3 local=sceneMap.transform.InverseTransformPoint(world);
            return Vector3.Distance(sceneMap.transform.TransformPoint(sceneMap.ModelBounds.ClosestPoint(local)),world);
        }
        void Next(Stage next) {CurrentStage=next;age=0;hum?.SetFloating(next==Stage.Arriving || next==Stage.WaitingForTouch);presentation?.SetWaiting(next==Stage.WaitingForTouch);}
        public static float Ease(float t) {t=Mathf.Clamp01(t);return t*t*t*(t*(t*6-15)+10);}
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now,float dt)
        {
            if(disposed || Complete)return;
            // Reading delay uses elapsed time even if rendering is slow; only the
            // animation steps retain their existing maximum delta.
            float elapsed=Mathf.Max(0,dt);
            dt=Mathf.Clamp(dt,0,.05f);
            if(CurrentStage==Stage.Arriving || CurrentStage==Stage.WaitingForTouch){
                floatingAge+=elapsed;
                if(departurePending)floatingAge=Mathf.Min(floatingAge,departureAt);
            }
            float previousAge = age;
            bool useElapsed = CurrentStage == Stage.WaitingForTouch || CurrentStage == Stage.Shrinking || CurrentStage == Stage.Growing;
            age += useElapsed ? elapsed : dt;
            if(CurrentStage!=Stage.WaitingForTouch)presentation.Step(0,elapsed,false,false);
            if(CurrentStage==Stage.Arriving)
            {
                float t=Ease(age/.8f);
                rockMaterial.SetFloat("_Opacity",t);
                SetMiniature(0,Mathf.Max(.001f,1.30f*Ease(Mathf.InverseLerp(.25f,.8f,age))));
                if(age>=.8f){rockMaterial.SetFloat("_ZWrite",1);rockMaterial.renderQueue=2000;Next(Stage.WaitingForTouch);}
                return;
            }
            if(CurrentStage==Stage.WaitingForTouch)
            {
                float distance=Mathf.Min(Distance(left,now),Distance(right,now));
                bool near=distance<=.18f;
                var head=Camera.main;
                bool looking=head!=null && head.isActiveAndEnabled && FacingPoint(head.transform.position,
                    head.transform.forward,TouchPoint,gazeConeDegrees);
                if(!looking)lookingAge=0;
                else lookingAge+=elapsed;
                if(!turning)gazeRepeatRemaining=Mathf.Max(0,gazeRepeatRemaining-elapsed);
                bool handApproached=near && !handNearPreviously;
                handNearPreviously=near;
                if(!departurePending && !turning && (handApproached || (looking && gazeRepeatRemaining<=0 && lookingAge>=Mathf.Max(.05f,gazeDwellSeconds)))) {
                    turning=true;turnAge=0;
                }
                // Proximity drives the rotation cue only. The presentation keeps its pulse
                // until a touch is accepted and waiting ends.
                bool interacting=near;
                if(turning)
                {
                    turnAge+=dt;
                    ProximityTurns=Ease(turnAge/1.1f);
                    SetMiniature(360*ProximityTurns);
                    if(turnAge>=1.1f){
                        turning=false;lookingAge=0;
                        gazeRepeatRemaining=Mathf.Max(0,gazeRepeatPauseSeconds);
                        SetMiniature(0);
                    }
                }
                if(!turning)SetMiniature(0);
                if(!departurePending && distance<=.022f){
                    departurePending=true;
                    departureAt=NextFloatingBoundary(floatingAge,floatPeriodSeconds);
                }
                presentation.Step(age,elapsed,!departurePending,interacting);
                if(departurePending && floatingAge>=departureAt)
                {
                    flightPosition=map.transform.position;flightRotation=map.transform.rotation;flightScale=map.transform.localScale;
                    presentation.PlayDepartureSound();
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
                if(age>=FlightSeconds)Next(Stage.Shrinking);
                return;
            }
            if(CurrentStage==Stage.Shrinking)
            {
                if (previousAge < RockSoundStartAge && age >= RockSoundStartAge && rockRiseAudio.clip != null)
                    rockRiseAudio.Play();
                float t=Ease(age/ShrinkSeconds);
                SetRockScale(Vector3.Lerp(pedestalScale,Vector3.one*.004f,t));
                if(age>=ShrinkSeconds){SetRockEmergence(0);rock.gameObject.SetActive(true);Next(Stage.Growing);}
                return;
            }
            if(CurrentStage==Stage.Growing)
            {
                SetRockEmergence(Mathf.Max(0,age-GrowthDelaySeconds)/GrowthSeconds);
                if(age>=GrowthSeconds+GrowthDelaySeconds)
                {
                    // Exact same mesh, transform and shader: the replacement occurs in one frame.
                    rock.SetPositionAndRotation(finalRockPosition,finalRockRotation);rock.localScale=finalRockScale;
                    course.Backdrop.SetIntroHoldReveal(0);course.SetCliffReveal(1);
                    rock.gameObject.SetActive(false);
                    course.ClimbRun.GetComponent<DemoRopeTraverse>()?.ShowCheckpointCharacter();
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
        void SetRockEmergence(float progress)
        {
            float t=Mathf.Clamp01(progress);
            // Rise first, then increasingly expand; both ease to an exact final pose.
            float size=Mathf.Lerp(.5f,1, Ease(t*t));
            SetRockScale(Vector3.one*size);
            rock.position-=Vector3.up*(emergenceDepth*(1-Ease(t)));
        }
        void SetRockScale(Vector3 scale)
        {
            rock.localScale=Vector3.Scale(finalRockScale,scale);
            rock.SetPositionAndRotation(finalRockPosition+finalRockRotation*Vector3.Scale(pivot,finalRockScale-rock.localScale),finalRockRotation);
        }
        void RestoreMap()
        {
            presentation?.Dispose();
            if(map!=null){map.transform.SetPositionAndRotation(finalMapPosition,finalMapRotation);map.transform.localScale=finalMapScale;}
            publisher?.EndIntro();
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;hum?.Stop();RestoreMap();
            if (rockRiseAudio != null) { rockRiseAudio.Stop(); Destroy(rockRiseAudio.gameObject); }
            if(course!=null)course.Amplification?.SetDebugPresentation(true);
            if(course!=null && course.Backdrop!=null)course.Backdrop.SetIntroHoldReveal(1);
            if(rock!=null){rock.gameObject.SetActive(false);Destroy(rock.gameObject);}
            if(rockMaterial!=null)Destroy(rockMaterial);
        }
        void OnDestroy()=>Dispose();
    }
}
#endif
