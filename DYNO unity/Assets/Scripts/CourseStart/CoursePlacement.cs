#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.XR;

namespace SuperVision.CourseStart
{
    public struct CourseHeadSample
    {
        public bool valid;
        public bool hasHorizontalForward;
        // A device floor is intentionally independent from head validity. It is captured
        // with the accepted placement and never used as a live movement input.
        public bool hasFloor;
        public float floorY;
        public Pose pose;
        public int cameraId, parentId;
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
            return new CourseHeadSample { valid=valid, hasHorizontalForward=horizontal, pose=new Pose(head.position,valid&&horizontal?Quaternion.LookRotation(forward):Quaternion.identity),
                hasFloor=hasFloor,floorY=floorY,cameraId=camera.GetInstanceID(),parentId=head.parent!=null?head.parent.GetInstanceID():0,parentMatrix=matrix };
        }
        static bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsInfinity(p.x)&&!float.IsNaN(p.y)&&!float.IsInfinity(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.z);
        public bool SameSpace(CourseHeadSample other)
        {
            if(cameraId!=other.cameraId||parentId!=other.parentId)return false;
            for(int i=0;i<16;i++)if(Mathf.Abs(parentMatrix[i]-other.parentMatrix[i])>.0001f)return false;
            return true;
        }
        // Used only before playing; normal head motion never moves the committed world.
        public bool StillUsable(CourseHeadSample current)=>current.valid&&SameSpace(current);
    }
    public sealed class CoursePlacementGate
    {
        // Capture once as soon as tracking and a horizontal heading are available.
        // Head motion is expected; repeated reads do not prove source freshness.
        public bool Observe(CourseHeadSample sample,out CourseHeadSample ready)
        {
            ready=sample;
            // Floor classification can arrive late (and is absent in Simulator). Use it when
            // available, but never prevent a playable course solely because it is unavailable;
            // PlaceholderCourseView then uses its documented eye-height fallback.
            return sample.valid&&sample.hasHorizontalForward;
        }
    }
}
#endif
