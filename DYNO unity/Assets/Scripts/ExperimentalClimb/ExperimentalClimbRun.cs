#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using UnityEngine;
using SuperVision.Climbing;
namespace SuperVision.ExperimentalClimb
{
    // Adapts the teammate-owned prefab/surface/feedback APIs. No SwiftReachCourse or legacy binder.
    public sealed class ExperimentalClimbRun : MonoBehaviour,IClimbContacts
    {
        public static readonly Vector3[] FixturePositions={new Vector3(-.17f,-.25f,.48f),new Vector3(.17f,-.07f,.48f),new Vector3(-.17f,.11f,.48f),new Vector3(.17f,.29f,.48f),new Vector3(-.12f,.47f,.48f)};
        public const float FixtureGoal=.72f;
        public readonly List<ClimbingHold> Holds=new List<ClimbingHold>();
        readonly List<HoldFeedbackController> feedback=new List<HoldFeedbackController>();
        readonly HashSet<int> usedHolds=new HashSet<int>();
        
        Transform movingRoot;
        ClimbXRInput input;
        public VerticalClimbMotor Motor {get;private set;}
        public bool IsPaused {get;private set;}=true;
        public bool UsedSimulatedInput {get;private set;}
        public event Action Completed;
        public event Action TrackingRestRequested;
        ClimbHandFrame mockLeft,mockRight;
        float missingTime;
        bool completionSent;
        public int Count=>Holds.Count;
        public float Height(int hold)=>FixturePositions[hold].y;
        public float Distance(int hold,Vector3 contact)=>Holds[hold].GetGrabSurfaceDistance(transform.TransformPoint(contact));
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentGripMode();
#endif
        public void Initialize(GameObject prefab,Transform wall,Material material)
        {
            movingRoot=new GameObject("Climb moving scenery").transform;movingRoot.SetParent(transform,false);
            wall.SetParent(movingRoot,false);wall.localPosition=new Vector3(0,.8f,.58f);wall.localScale=new Vector3(1.8f,3,.05f);
            for(int i=0;i<FixturePositions.Length;i++)
            {
                var hold=HoldRuntimeSpawner.Spawn(prefab,movingRoot,FixturePositions[i],Quaternion.identity,Vector3.one,$"ClimbFixture_{i+1:00}",HoldHand.Either);
                if(hold==null)throw new InvalidOperationException("Team hold spawn failed");
                Holds.Add(hold);feedback.Add(hold.GetComponent<HoldFeedbackController>());
            }
            var settings=new ClimbPrototypeSettings();
#if UNITY_VISIONOS && !UNITY_EDITOR
            settings.autoGrab=RC_DevelopmentGripMode()==0;
#endif
            Motor=new VerticalClimbMotor(settings,new PrototypeGripProvider(settings),this,Holds.Count-1,FixtureGoal);
            input=gameObject.AddComponent<ClimbXRInput>();input.gameFrame=transform;
            RefreshFeedback();
        }
        public void SetPaused(bool paused){IsPaused=paused;missingTime=0;Motor?.Suspend();RefreshFeedback();}
        // Explicit development input adapter. Never enabled by ordinary app startup.
        public void SetSimulatedHands(ClimbHandFrame left,ClimbHandFrame right){UsedSimulatedInput=true;mockLeft=left;mockRight=right;}
        System.Collections.IEnumerator Start()
        {
            // Model variants are instantiated by ClimbingHold.Start. Fit only this fixture's
            // instances after that lifecycle; never alter the shared prefab or model assets.
            while(Holds.Count==0 || !Holds[0].gameObject.activeInHierarchy) yield return null;
            yield return null;
            foreach(var hold in Holds)
            {
                bool found=false;Bounds bounds=default;
                foreach(var renderer in hold.GetComponentsInChildren<Renderer>(true))
                {
                    if(!renderer.enabled)continue;
                    if(!found){bounds=renderer.bounds;found=true;}else bounds.Encapsulate(renderer.bounds);
                }
                if(found && bounds.size.magnitude>.001f)
                {
                    float size=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
                    hold.transform.localScale*=.12f/size;
                }
            }
        }
        void LateUpdate()
        {
            if(Motor==null || IsPaused || completionSent)return;
            var left=UsedSimulatedInput?mockLeft:input.Read(0);var right=UsedSimulatedInput?mockRight:input.Read(1);
            double now=Time.realtimeSinceStartupAsDouble;
            bool visible=(left.tracked && now-left.sourceTime<.12)||(right.tracked&&now-right.sourceTime<.12);
            missingTime=visible?0:missingTime+Time.unscaledDeltaTime;
            float previousHeight=Motor.Height;
            Motor.Step(left,right,now);
            if(Motor.Height>previousHeight && Motor.Owner>=0)usedHolds.Add(Motor.Grips.Held(Motor.Owner));
            movingRoot.localPosition=Vector3.down*Motor.Height;
            RefreshFeedback();
            if(Motor.Completed)
            {
                completionSent=true;IsPaused=true;Debug.Log($"[ExperimentalClimb] Completed height={Motor.Height:F3} simulated={UsedSimulatedInput}");Completed?.Invoke();
            }
            else if(missingTime>=1){SetPaused(true);TrackingRestRequested?.Invoke();}
        }
        void RefreshFeedback()
        {
            if(Motor==null)return;
            for(int i=0;i<feedback.Count;i++)
            {
                bool held=Motor.Grips.Held(0)==i||Motor.Grips.Held(1)==i;
                feedback[i].SetHandAvailability(true);
                feedback[i].SetState(Motor.Completed&&i==Motor.FinalHold?HoldFeedbackState.Completed:held?HoldFeedbackState.Holding:usedHolds.Contains(i)?HoldFeedbackState.Completed:HoldFeedbackState.Target);
            }
        }
    }
}
#endif
