#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.XR;

namespace SuperVision.CourseStart
{
    public static class CourseRuntimePlatform
    {
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ProbeIsSimulator();
        public static bool IsSimulator { get; } = RC_ProbeIsSimulator() != 0;
        public static bool RequiresTrackedFloor => !IsSimulator;
#else
        public static bool IsSimulator => false;
        public static bool RequiresTrackedFloor => false;
#endif
    }

    public struct CourseHeadSample
    {
        public bool valid;
        public bool hasHorizontalForward;
        // A device floor is intentionally independent from head validity. It is captured
        // with the accepted placement and never used as a live movement input.
        public bool hasFloor;
        public float floorY;
        public bool requiresFreshPose, freshPose;
        public Pose pose;
        public int cameraId, parentId;
        public int poseVisit, originEpoch;
        public Matrix4x4 parentMatrix;
        public static CourseHeadSample Read()
        {
            var camera=Camera.main;
            if(camera==null)return default;
            var head=camera.transform;
            bool tracked=true;
#if UNITY_VISIONOS && !UNITY_EDITOR
            var device=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            tracked=device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked,out bool isTracked) && isTracked;
            if(device.TryGetFeatureValue(CommonUsages.trackingState,out InputTrackingState state))
                tracked &= (state & (InputTrackingState.Position|InputTrackingState.Rotation)) == (InputTrackingState.Position|InputTrackingState.Rotation);
            tracked &= UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady();
#endif
            var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            var matrix=head.parent!=null?head.parent.localToWorldMatrix:Matrix4x4.identity;
            bool finite=Finite(head.position)&&Finite(forward);
            for(int i=0;i<16;i++)finite &= !float.IsNaN(matrix[i])&&!float.IsInfinity(matrix[i]);
            bool valid=tracked&&finite;
            bool horizontal=forward.sqrMagnitude>.01f;
            bool hasFloor=CourseFloorTracker.TryGetFloor(head,out float floorY);
            var sample=new CourseHeadSample { valid=valid, hasHorizontalForward=horizontal, pose=new Pose(head.position,valid&&horizontal?Quaternion.LookRotation(forward):Quaternion.identity),
                hasFloor=hasFloor,floorY=floorY,cameraId=camera.GetInstanceID(),parentId=head.parent!=null?head.parent.GetInstanceID():0,parentMatrix=matrix };
#if UNITY_VISIONOS && !UNITY_EDITOR
            sample.ApplyReadiness(camera.GetComponent<CoursePoseReadiness>());
#endif
            return sample;
        }
        public void ApplyReadiness(CoursePoseReadiness observer)
        {
            requiresFreshPose=true;
            if(observer==null){valid=false;return;}
            freshPose=observer.TryGetPlacementPose(out var applied,out originEpoch);
            poseVisit=observer.Visit;
            // Freshness is a capture condition. A render/scene-load stall after capture is not tracking loss.
            valid &= observer.TrackingSpaceValid;
            if(!freshPose)return;
            var forward=Vector3.ProjectOnPlane(applied.rotation*Vector3.forward,Vector3.up);
            hasHorizontalForward=forward.sqrMagnitude>.01f;
            valid &= Finite(applied.position)&&Finite(forward);
            pose=new Pose(applied.position,valid&&hasHorizontalForward?Quaternion.LookRotation(forward):Quaternion.identity);
        }
        static bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsInfinity(p.x)&&!float.IsNaN(p.y)&&!float.IsInfinity(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.z);
        public bool SameSpace(CourseHeadSample other)
        {
            if(cameraId!=other.cameraId||parentId!=other.parentId||poseVisit!=other.poseVisit||originEpoch!=other.originEpoch)return false;
            for(int i=0;i<16;i++)if(Mathf.Abs(parentMatrix[i]-other.parentMatrix[i])>.0001f)return false;
            return true;
        }
        // Used only before playing; normal head motion never moves the committed world.
        public bool StillUsable(CourseHeadSample current)=>current.valid&&SameSpace(current);
    }
    public sealed class CoursePlacementGate
    {
        readonly bool requiresFloor;
        public CoursePlacementGate() : this(CourseRuntimePlatform.RequiresTrackedFloor) { }
        // Explicit policy also lets Editor checks exercise the real device gate.
        public CoursePlacementGate(bool requiresFloor) { this.requiresFloor = requiresFloor; }
        // Capture once as soon as tracking and a horizontal heading are available.
        // Head motion is expected; repeated reads do not prove source freshness.
        public bool CanPlaceWithFallback(CourseHeadSample sample) =>
            sample.valid && sample.hasHorizontalForward &&
            (!sample.requiresFreshPose || sample.freshPose);

        public bool Observe(CourseHeadSample sample,out CourseHeadSample ready)
        {
            ready=sample;
            bool placementReady = CanPlaceWithFallback(sample);
            // Prefer an ARKit Floor plane during initial placement. Never substitute a desk
            // or another unclassified horizontal plane on device. The simulator has no
            // plane provider, but still needs the same valid, fresh head pose.
            placementReady &= !requiresFloor || sample.hasFloor;
            return placementReady;
        }
    }
}
#endif
