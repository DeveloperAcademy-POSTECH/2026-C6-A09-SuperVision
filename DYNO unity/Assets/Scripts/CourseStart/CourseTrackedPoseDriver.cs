using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace SuperVision.CourseStart
{
    // Keeps the package's rendering/tracking behavior. Readiness is only consumed by course placement.
    public class CourseTrackedPoseDriver : TrackedPoseDriver
    {
        [Serializable] public sealed class Evidence
        {
            public int visit, originEpoch, appliedEpoch, appliedFrame, positionDevice, rotationDevice, trackingDevice;
            public long inputSequence, positionSequence, rotationSequence, appliedPositionSequence, appliedRotationSequence;
            public double positionReceived, rotationReceived, appliedAt;
            public string reason="not-applied", positionControl, rotationControl, originMode;
            public bool spaceReady, originReady, fresh;
            public Vector3 appliedPosition, rawPosition;
        }
        struct PositionEvent { public long sequence; public double time; public Vector3 value; }
        struct RotationEvent { public long sequence; public double time; public Quaternion value; }
        readonly Dictionary<InputControl,PositionEvent> positions=new Dictionary<InputControl,PositionEvent>();
        readonly Dictionary<InputControl,RotationEvent> rotations=new Dictionary<InputControl,RotationEvent>();
        readonly List<XRInputSubsystem> subsystems=new List<XRInputSubsystem>();
        readonly HashSet<XRInputSubsystem> subscribed=new HashSet<XRInputSubsystem>();
        readonly Evidence evidence=new Evidence();
        XROrigin origin;
        long sequence, barrier;
        int visit, epoch;
        bool previousSpace, hasSpace, originPending, hasParent;
        int parentId;
        Matrix4x4 parentMatrix;
        Pose applied;
        const double MaximumAge=.25;
#if UNITY_EDITOR
        // Only platform availability is injected; checks still use real Input System events and camera application.
        public Func<bool> SpaceReadyOverride, OriginReadyOverride;
#endif

        protected new void OnEnable()
        {
            positions.Clear();rotations.Clear();hasSpace=hasParent=false;
            Invalidate();
            InputSystem.onEvent+=ObserveInput;
            base.OnEnable();
        }
        protected new void OnDisable()
        {
            InputSystem.onEvent-=ObserveInput;
            foreach(var subsystem in subscribed)subsystem.trackingOriginUpdated-=OriginUpdated;
            subscribed.Clear();Invalidate();base.OnDisable();
        }
        void Invalidate() { barrier=sequence;epoch++;evidence.fresh=false; }
        public void BeginPlacementVisit()
        {
            visit++;Invalidate();RefreshSpace();
        }
        protected virtual bool SpaceReady()
        {
#if UNITY_EDITOR
            if(SpaceReadyOverride!=null)return SpaceReadyOverride();
#endif
#if UNITY_VISIONOS && !UNITY_EDITOR
            return UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady();
#else
            return true;
#endif
        }
        protected virtual bool OriginReady(out string mode)
        {
#if UNITY_EDITOR
            if(OriginReadyOverride!=null){mode="ControlledEditor";return OriginReadyOverride();}
#endif
            if(origin==null)origin=GetComponentInParent<XROrigin>();
            SubsystemManager.GetSubsystems(subsystems);
            bool running=false;
            foreach(var subsystem in subsystems) {
                if(subscribed.Add(subsystem))subsystem.trackingOriginUpdated+=OriginUpdated;
                if(!subsystem.running)continue;
                running=true;
                var reported=subsystem.GetTrackingOriginMode();
                mode=reported.ToString();
                if(origin==null || reported==TrackingOriginModeFlags.Unknown || origin.CurrentTrackingOriginMode!=reported)return false;
                var offset=origin.CameraFloorOffsetObject;
                float expected=reported==TrackingOriginModeFlags.Floor?0:origin.CameraYOffset;
                if(offset==null || Mathf.Abs(offset.transform.localPosition.y-expected)>.0001f)return false;
            }
            mode=origin!=null?origin.CurrentTrackingOriginMode.ToString():"Missing";
            return running;
        }
        void OriginUpdated(XRInputSubsystem subsystem)
        {
            // Coalesce notifications until a pose from the new origin has actually been applied.
            if(!originPending){Invalidate();originPending=true;}
        }
        void RefreshSpace()
        {
            bool space=SpaceReady();
            if(!hasSpace || space!=previousSpace){Invalidate();hasSpace=true;previousSpace=space;}
            int id=transform.parent!=null?transform.parent.GetInstanceID():0;
            var matrix=transform.parent!=null?transform.parent.localToWorldMatrix:Matrix4x4.identity;
            bool changed=hasParent && id!=parentId;
            if(hasParent)for(int i=0;i<16;i++)changed|=Mathf.Abs(parentMatrix[i]-matrix[i])>.0001f;
            if(changed)Invalidate();
            hasParent=true;parentId=id;parentMatrix=matrix;
            evidence.visit=visit;evidence.originEpoch=epoch;evidence.spaceReady=space;
            evidence.originReady=OriginReady(out var mode);evidence.originMode=mode;
        }
        void ObserveInput(InputEventPtr inputEvent, UnityEngine.InputSystem.InputDevice device)
        {
            if(!isActiveAndEnabled || (!inputEvent.IsA<StateEvent>()&&!inputEvent.IsA<DeltaStateEvent>()))return;
            RefreshSpace();sequence++;evidence.inputSequence=sequence;
            double now=Time.realtimeSinceStartupAsDouble;
            var action=positionInput.action;
            if(action!=null)foreach(var control in action.controls)
                if(control.device==device && control is Vector3Control position && position.ReadValueFromEvent(inputEvent,out Vector3 value))
                    positions[control]=new PositionEvent{sequence=sequence,time=now,value=value};
            action=rotationInput.action;
            if(action!=null)foreach(var control in action.controls)
                if(control.device==device && control is QuaternionControl rotation && rotation.ReadValueFromEvent(inputEvent,out Quaternion value))
                    rotations[control]=new RotationEvent{sequence=sequence,time=now,value=value};
        }
        protected override void SetLocalTransform(Vector3 newPosition, Quaternion newRotation)
        {
            base.SetLocalTransform(newPosition,newRotation);
            RefreshSpace();
            evidence.fresh=false;evidence.reason="space-not-ready";
            if(!evidence.spaceReady)return;
            evidence.reason="origin-not-ready";
            if(!evidence.originReady)return;
            var p=ResolvePosition();var r=ResolveRotation();
            var tracking=trackingStateInput.action;
            var t=tracking!=null?tracking.activeControl:null;
            // A stationary valid zero value can have no active control. Accept only an unambiguous source.
            if(t==null && tracking!=null && tracking.controls.Count==1)t=tracking.controls[0];
            evidence.positionControl=p!=null?p.path:"";evidence.rotationControl=r!=null?r.path:"";
            evidence.positionDevice=p!=null?p.device.deviceId:0;evidence.rotationDevice=r!=null?r.device.deviceId:0;
            evidence.trackingDevice=t!=null?t.device.deviceId:0;
            evidence.reason="missing-or-mixed-input-source";
            if(p==null||r==null||t==null||p.device!=r.device||p.device!=t.device)return;
            evidence.reason="tracking-invalid";
            int state=tracking.ReadValue<int>();
            if((state&3)!=3){if(!originPending){Invalidate();originPending=true;}return;}
            evidence.reason="no-new-pose-event";
            if(!positions.TryGetValue(p,out var pos)||!rotations.TryGetValue(r,out var rot))return;
            evidence.positionSequence=pos.sequence;evidence.rotationSequence=rot.sequence;
            evidence.positionReceived=pos.time;evidence.rotationReceived=rot.time;evidence.rawPosition=pos.value;
            if(pos.sequence<=barrier||rot.sequence<=barrier)return;
            double now=Time.realtimeSinceStartupAsDouble;
            evidence.reason="pose-event-too-old";
            if(now-pos.time>MaximumAge||now-rot.time>MaximumAge)return;
            evidence.reason="pose-not-applied";
            if((newPosition-pos.value).sqrMagnitude>1e-10f||Quaternion.Angle(newRotation,rot.value)>.01f)return;
            if((transform.localPosition-newPosition).sqrMagnitude>1e-10f||Quaternion.Angle(transform.localRotation,newRotation)>.01f)return;
            applied=new Pose(transform.position,transform.rotation);
            evidence.appliedPosition=applied.position;evidence.appliedEpoch=epoch;evidence.appliedFrame=Time.frameCount;
            evidence.appliedPositionSequence=pos.sequence;evidence.appliedRotationSequence=rot.sequence;evidence.appliedAt=now;
            evidence.reason="ready";evidence.fresh=true;originPending=false;
        }
        InputControl ResolvePosition()
        {
            var action=positionInput.action;if(action==null)return null;
            if(action.activeControl!=null)return action.activeControl;
            InputControl found=null;
            foreach(var control in action.controls)if(positions.TryGetValue(control,out var value)&&value.sequence>barrier) {
                if(found!=null)return null;found=control;
            }
            return found;
        }
        InputControl ResolveRotation()
        {
            var action=rotationInput.action;if(action==null)return null;
            if(action.activeControl!=null)return action.activeControl;
            InputControl found=null;
            foreach(var control in action.controls)if(rotations.TryGetValue(control,out var value)&&value.sequence>barrier) {
                if(found!=null)return null;found=control;
            }
            return found;
        }
        public bool TryGetPlacementPose(out Pose pose,out int originEpoch)
        {
            RefreshSpace();pose=applied;originEpoch=epoch;
            double now=Time.realtimeSinceStartupAsDouble;
            bool current=evidence.fresh&&evidence.appliedEpoch==epoch&&evidence.spaceReady&&evidence.originReady &&
                now-evidence.positionReceived<=MaximumAge&&now-evidence.rotationReceived<=MaximumAge;
            return current;
        }
        public Evidence CaptureEvidence()
        {
            TryGetPlacementPose(out _,out _);
            return evidence;
        }
    }
}
