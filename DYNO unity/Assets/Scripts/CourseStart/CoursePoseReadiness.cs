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
    // Observes the package pose driver without writing camera transforms.
    // Re-entry may re-enable its actions and request a real device sync.
    public sealed class CoursePoseReadiness : MonoBehaviour
    {
        [Serializable] public sealed class Evidence
        {
            public int visit, originEpoch, appliedEpoch, appliedFrame, positionDevice, rotationDevice, trackingDevice;
            public long inputSequence, positionSequence, rotationSequence, appliedPositionSequence, appliedRotationSequence;
            public double positionReceived, rotationReceived, positionEventTime, rotationEventTime, appliedAt, barrierAt;
            public string reason="not-applied", positionControl, rotationControl, originMode, trackingValidation;
            public bool spaceReady, originReady, fresh, trackingSpaceValid;
            public Vector3 appliedPosition, rawPosition;
        }
        struct PositionEvent { public long sequence; public double time, sourceTime; public Vector3 value; }
        struct RotationEvent { public long sequence; public double time, sourceTime; public Quaternion value; }
        readonly Dictionary<InputControl,PositionEvent> positions=new Dictionary<InputControl,PositionEvent>();
        readonly Dictionary<InputControl,RotationEvent> rotations=new Dictionary<InputControl,RotationEvent>();
        readonly List<XRInputSubsystem> subsystems=new List<XRInputSubsystem>();
        readonly HashSet<XRInputSubsystem> subscribed=new HashSet<XRInputSubsystem>();
        readonly Evidence evidence=new Evidence();
        XROrigin origin;
        long sequence, barrier;
        int visit, epoch;
        bool previousSpace, hasSpace, originPending, hasParent, hasOrigin, previousOriginReady;
        string previousOriginMode;
        int parentId, previousPoseDevice;
        Matrix4x4 parentMatrix;
        Pose applied;
        const double MaximumAge=.25;
        public int Visit=>visit;
        public bool TrackingSpaceValid=>evidence.trackingSpaceValid;
        TrackedPoseDriver observedDriver;
        TrackedPoseDriver PoseDriver { get { if(observedDriver==null)observedDriver=GetComponent<TrackedPoseDriver>();return observedDriver; } }
#if UNITY_EDITOR
        // Only platform availability is injected; checks still use real Input System events and camera application.
        public Func<bool> SpaceReadyOverride, OriginReadyOverride;
#endif

        void OnEnable()
        {
            positions.Clear();rotations.Clear();hasSpace=hasParent=hasOrigin=false;previousPoseDevice=0;
            Invalidate();
            InputSystem.onEvent+=ObserveInput;
            InputSystem.onAfterUpdate+=ObserveAppliedPose;
            Application.onBeforeRender+=ObserveAppliedPose;
        }
        void OnDisable()
        {
            InputSystem.onEvent-=ObserveInput;
            foreach(var subsystem in subscribed)subsystem.trackingOriginUpdated-=OriginUpdated;
            subscribed.Clear();Invalidate();
            InputSystem.onAfterUpdate-=ObserveAppliedPose;Application.onBeforeRender-=ObserveAppliedPose;
        }
        void Invalidate() {
            barrier=sequence;epoch++;evidence.barrierAt=Time.realtimeSinceStartupAsDouble;
            evidence.fresh=false;evidence.reason="awaiting-pose-after-origin-or-visit";
        }
        public void BeginPlacementVisit()
        {
            visit++;Invalidate();RefreshSpace();
#if UNITY_VISIONOS && !UNITY_EDITOR
            RecoverHeadInput();
#endif
        }
        // Reconnect only the HMD and this camera's actions. Never synthesize a
        // pose or approve a cached camera transform as a new input event.
        public void RecoverHeadInput()
        {
            if (!isActiveAndEnabled || PoseDriver == null || !PoseDriver.isActiveAndEnabled || !SpaceReady()) return;
            foreach (var device in InputSystem.devices) {
                if (!(device is XRHMD)) continue;
                if (!device.enabled) InputSystem.EnableDevice(device);
                InputSystem.TrySyncDevice(device);
            }
            var position = PoseDriver.positionInput.action;
            var rotation = PoseDriver.rotationInput.action;
            var tracking = PoseDriver.trackingStateInput.action;
            if (position != null && !position.enabled) position.Enable();
            if (rotation != null && !rotation.enabled) rotation.Enable();
            if (tracking != null && tracking.bindings.Count > 0 && !tracking.enabled) tracking.Enable();
            positions.Clear(); rotations.Clear(); Invalidate();
            Debug.Log("[DevelopmentPose] input-recovery focus=" + Application.isFocused +
                " positionEnabled=" + (position != null && position.enabled) +
                " rotationEnabled=" + (rotation != null && rotation.enabled));
        }
        bool SpaceReady()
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
        bool OriginReady(out string mode)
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
            bool originReady=OriginReady(out var mode);
            if(hasOrigin&&(originReady!=previousOriginReady||mode!=previousOriginMode))Invalidate();
            hasOrigin=true;previousOriginReady=originReady;previousOriginMode=mode;
            evidence.visit=visit;evidence.originEpoch=epoch;evidence.spaceReady=space;
            evidence.originReady=originReady;evidence.originMode=mode;
        }
        void ObserveInput(InputEventPtr inputEvent, UnityEngine.InputSystem.InputDevice device)
        {
            if(!isActiveAndEnabled || (!inputEvent.IsA<StateEvent>()&&!inputEvent.IsA<DeltaStateEvent>()))return;
            RefreshSpace();sequence++;evidence.inputSequence=sequence;
            double now=Time.realtimeSinceStartupAsDouble;
            var action=PoseDriver.positionInput.action;
            if(action!=null)foreach(var control in action.controls)
                if(control.device==device && control is Vector3Control position && position.ReadValueFromEvent(inputEvent,out Vector3 value))
                    positions[control]=new PositionEvent{sequence=sequence,time=now,sourceTime=inputEvent.time,value=value};
            action=PoseDriver.rotationInput.action;
            if(action!=null)foreach(var control in action.controls)
                if(control.device==device && control is QuaternionControl rotation && rotation.ReadValueFromEvent(inputEvent,out Quaternion value))
                    rotations[control]=new RotationEvent{sequence=sequence,time=now,sourceTime=inputEvent.time,value=value};
        }
        void LateUpdate()=>ObserveAppliedPose();
        void ObserveAppliedPose()
        {
            if(PoseDriver==null)return;
            var newPosition=PoseDriver.positionInput.action.ReadValue<Vector3>();
            var newRotation=PoseDriver.rotationInput.action.ReadValue<Quaternion>();
            RefreshSpace();
            evidence.fresh=false;evidence.trackingSpaceValid=false;evidence.reason="space-not-ready";
            if(!evidence.spaceReady)return;
            evidence.reason="origin-not-ready";
            if(!evidence.originReady)return;
            var p=ResolvePosition();var r=ResolveRotation();
            var tracking=PoseDriver.trackingStateInput.action;
            bool hasTrackingBindings=tracking!=null&&tracking.bindings.Count>0;
            var t=hasTrackingBindings?tracking.activeControl:p;
            // A stationary valid zero value can have no active control. Accept only an unambiguous source.
            if(t==null && hasTrackingBindings && tracking.controls.Count==1)t=tracking.controls[0];
            evidence.positionControl=p!=null?p.path:"";evidence.rotationControl=r!=null?r.path:"";
            evidence.positionDevice=p!=null?p.device.deviceId:0;evidence.rotationDevice=r!=null?r.device.deviceId:0;
            evidence.trackingDevice=t!=null?t.device.deviceId:0;
            evidence.reason="missing-or-mixed-input-source";
            double now=Time.realtimeSinceStartupAsDouble;
            if(p==null||r==null||t==null||p.device!=r.device||p.device!=t.device)return;
            if(previousPoseDevice!=0 && previousPoseDevice!=p.device.deviceId)Invalidate();
            previousPoseDevice=p.device.deviceId;
            evidence.reason="tracking-invalid";
            bool tracked;
            if(hasTrackingBindings) {
                evidence.trackingValidation="tracking-state-action";
                tracked=(tracking.ReadValue<int>()&3)==3;
            } else {
                // visionOS exposes isTracked but does not supply the trackingState feature.
                // The package driver's documented unbound-state fallback applies position+rotation;
                // placement additionally requires isTracked and fresh pose fields from that same HMD.
                evidence.trackingValidation="head-isTracked-and-fresh-pose";
                var isTracked=p.device.TryGetChildControl<ButtonControl>("isTracked");
                tracked=isTracked!=null&&isTracked.isPressed;
            }
            if(!tracked){if(!originPending){Invalidate();originPending=true;}return;}
            evidence.trackingSpaceValid=true;
            evidence.reason="no-new-pose-event";
            if(!positions.TryGetValue(p,out var pos)||!rotations.TryGetValue(r,out var rot))return;
            evidence.positionSequence=pos.sequence;evidence.rotationSequence=rot.sequence;
            evidence.positionReceived=pos.time;evidence.rotationReceived=rot.time;evidence.rawPosition=pos.value;
            evidence.positionEventTime=pos.sourceTime;evidence.rotationEventTime=rot.sourceTime;
            if(pos.sequence<=barrier||rot.sequence<=barrier)return;
            evidence.reason="pose-event-too-old";
            if(now-pos.time>MaximumAge||now-rot.time>MaximumAge||now-pos.sourceTime>MaximumAge||now-rot.sourceTime>MaximumAge ||
                pos.sourceTime<evidence.barrierAt||rot.sourceTime<evidence.barrierAt)return;
            evidence.reason="pose-not-applied";
            if((newPosition-pos.value).sqrMagnitude>1e-10f||!SameRotation(newRotation,rot.value))return;
            if((transform.localPosition-newPosition).sqrMagnitude>1e-10f||!SameRotation(transform.localRotation,newRotation))return;
            applied=new Pose(transform.position,transform.rotation);
            evidence.appliedPosition=applied.position;evidence.appliedEpoch=epoch;evidence.appliedFrame=Time.frameCount;
            evidence.appliedPositionSequence=pos.sequence;evidence.appliedRotationSequence=rot.sequence;evidence.appliedAt=now;
            evidence.reason="ready";evidence.fresh=true;originPending=false;
        }
        InputControl ResolvePosition()
        {
            var action=PoseDriver.positionInput.action;if(action==null)return null;
            if(action.activeControl!=null)return action.activeControl;
            InputControl found=null;
            foreach(var control in action.controls)if(positions.TryGetValue(control,out var value)&&value.sequence>barrier) {
                if(found!=null)return null;found=control;
            }
            return found;
        }
        static bool SameRotation(Quaternion a,Quaternion b)
        {
            // Quaternion.Angle(q,q) can be nonzero due to float rounding. Also accept the equivalent -q.
            return (Mathf.Abs(a.x-b.x)<.00001f&&Mathf.Abs(a.y-b.y)<.00001f&&Mathf.Abs(a.z-b.z)<.00001f&&Mathf.Abs(a.w-b.w)<.00001f) ||
                (Mathf.Abs(a.x+b.x)<.00001f&&Mathf.Abs(a.y+b.y)<.00001f&&Mathf.Abs(a.z+b.z)<.00001f&&Mathf.Abs(a.w+b.w)<.00001f);
        }
        InputControl ResolveRotation()
        {
            var action=PoseDriver.rotationInput.action;if(action==null)return null;
            if(action.activeControl!=null)return action.activeControl;
            InputControl found=null;
            foreach(var control in action.controls)if(rotations.TryGetValue(control,out var value)&&value.sequence>barrier) {
                if(found!=null)return null;found=control;
            }
            return found;
        }
        public bool TryGetPlacementPose(out Pose pose,out int originEpoch)
        {
            // A driver can be re-enabled after our callback was registered. Recheck the actual
            // transform here so callback order never substitutes for pose coherence.
            ObserveAppliedPose();pose=applied;originEpoch=epoch;
            if(!isActiveAndEnabled||PoseDriver==null||!PoseDriver.isActiveAndEnabled)return false;
            double now=Time.realtimeSinceStartupAsDouble;
            bool current=evidence.fresh&&evidence.appliedEpoch==epoch&&evidence.spaceReady&&evidence.originReady &&
                now-evidence.positionReceived<=MaximumAge&&now-evidence.rotationReceived<=MaximumAge&&
                now-evidence.positionEventTime<=MaximumAge&&now-evidence.rotationEventTime<=MaximumAge;
            return current;
        }
        public Evidence CaptureEvidence()
        {
            TryGetPlacementPose(out _,out _);
            return evidence;
        }
    }
}
