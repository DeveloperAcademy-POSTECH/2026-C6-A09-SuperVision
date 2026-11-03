#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.XR;

namespace SuperVision.CourseStart
{
    public struct CourseHeadSample
    {
        public bool valid;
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
            bool valid=tracked&&finite&&forward.sqrMagnitude>.01f;
            return new CourseHeadSample { valid=valid, pose=new Pose(head.position,valid?Quaternion.LookRotation(forward):Quaternion.identity),
                cameraId=camera.GetInstanceID(),parentId=head.parent!=null?head.parent.GetInstanceID():0,parentMatrix=matrix };
        }
        static bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsInfinity(p.x)&&!float.IsNaN(p.y)&&!float.IsInfinity(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.z);
        public bool SameSpace(CourseHeadSample other)
        {
            if(cameraId!=other.cameraId||parentId!=other.parentId)return false;
            for(int i=0;i<16;i++)if(Mathf.Abs(parentMatrix[i]-other.parentMatrix[i])>.0001f)return false;
            return true;
        }
        // Used only before playing; normal head motion never moves the committed world.
        public bool StillUsable(CourseHeadSample current)=>current.valid&&SameSpace(current)&&Vector3.Distance(pose.position,current.pose.position)<=.1f;
    }
    public sealed class CoursePlacementGate
    {
        CourseHeadSample candidate;
        double since;
        int samples;
        public bool Observe(CourseHeadSample sample,double now,out CourseHeadSample ready)
        {
            ready=default;
            if(!sample.valid){samples=0;return false;}
            if(samples==0||!candidate.SameSpace(sample)||Vector3.Distance(candidate.pose.position,sample.pose.position)>.03f||Quaternion.Angle(candidate.pose.rotation,sample.pose.rotation)>5) {
                candidate=sample;since=now;samples=1;return false;
            }
            samples++;
            if(samples<3||now-since<.5)return false;
            ready=sample;return true;
        }
    }
}
#endif
