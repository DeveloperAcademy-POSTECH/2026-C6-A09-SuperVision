#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
namespace SuperVision.ExperimentalClimb
{
    // Observes the existing Unity subsystem; never creates an ARKit session/provider.
    public sealed class ClimbXRInput : MonoBehaviour
    {
        public Transform gameFrame;
        // #44: world-space offset added to the CONTACT point only (grab where the amplified
        // glove is). The wrist stays real, so rise and discontinuity checks use real movement.
        public System.Func<int,Vector3> ContactOffsetWorld;
        readonly List<XRHandSubsystem> systems=new List<XRHandSubsystem>();
        readonly ClimbHandFrame[] frames=new ClimbHandFrame[2];
        readonly bool[] squeezed=new bool[2];
        static readonly XRHandJointID[] GripTips={XRHandJointID.IndexTip,XRHandJointID.MiddleTip,XRHandJointID.RingTip,XRHandJointID.LittleTip};
        XRHandSubsystem source;
        // During an immersive-space transition, a retired provider may remain marked
        // running after the active provider has changed. Rebind if it goes quiet.
        const double SourceSilenceSeconds=.5;
        double lastCaptureTime=double.NegativeInfinity;
        public ClimbHandFrame Read(int hand)=>frames[hand];
        void Update()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if(source!=null && source.running && now-lastCaptureTime<=SourceSilenceSeconds)return;
            Detach();systems.Clear();SubsystemManager.GetSubsystems(systems);
            foreach(var candidate in systems)if(candidate.running){source=candidate;source.updatedHands+=Capture;lastCaptureTime=now;break;}
        }
        void Capture(XRHandSubsystem subsystem,XRHandSubsystem.UpdateSuccessFlags flags,XRHandSubsystem.UpdateType type)
        {
            if(subsystem!=source)return;
            lastCaptureTime=Time.realtimeSinceStartupAsDouble;
            if(type!=XRHandSubsystem.UpdateType.Dynamic || gameFrame==null)return;
            Transform origin=Camera.main!=null?Camera.main.transform.parent:null;
            for(int h=0;h<2;h++)
            {
                var hand=h==0?subsystem.leftHand:subsystem.rightHand;
                bool updated=(flags&(h==0?XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints:XRHandSubsystem.UpdateSuccessFlags.RightHandJoints))!=0;
                var frame=new ClimbHandFrame{sourceTime=Time.realtimeSinceStartupAsDouble};
                if(updated && hand.isTracked && hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist))
                {
                    Vector3 worldWrist=origin!=null?origin.TransformPoint(wrist.position):wrist.position;
                    frame.wrist=gameFrame.InverseTransformPoint(worldWrist);
                    frame.wristKnown=true;
                    if(!hand.GetJoint(XRHandJointID.MiddleDistal).TryGetPose(out var finger))
                    {
                        frames[h]=frame;
                        continue;
                    }
                    Vector3 worldContact=origin!=null?origin.TransformPoint(finger.position):finger.position;
                    if(ContactOffsetWorld!=null)worldContact+=ContactOffsetWorld(h);
                    frame.contact=gameFrame.InverseTransformPoint(worldContact);frame.tracked=true;
                    if(hand.GetJoint(XRHandJointID.MiddleProximal).TryGetPose(out var knuckle))
                    {
                        Vector3 palm=(wrist.position+knuckle.position)*.5f;
                        Vector3 worldPalm=origin!=null?origin.TransformPoint(palm):palm;
                        frame.measurementPalm=gameFrame.InverseTransformPoint(worldPalm);
                        var mp=frame.measurementPalm;
                        frame.measurementPalmKnown=!(float.IsNaN(mp.x)||float.IsNaN(mp.y)||float.IsNaN(mp.z)||float.IsInfinity(mp.x)||float.IsInfinity(mp.y)||float.IsInfinity(mp.z));
                        float total=0;bool valid=true;
                        foreach(var id in GripTips){if(hand.GetJoint(id).TryGetPose(out var tip))total+=Vector3.Distance(tip.position,palm);else valid=false;}
                        frame.gripKnown=valid;
                        // Candidate engineering threshold inherited from the local prototype; not calibrated pressure.
                        if(valid)squeezed[h]=total/GripTips.Length<.07f+(squeezed[h]?.004f:-.004f);else squeezed[h]=false;
                        frame.squeezed=squeezed[h];
                    }
                }
                frames[h]=frame;
            }
        }
        public void ClearFrames(){for(int h=0;h<2;h++){frames[h]=default;squeezed[h]=false;}}
        void Detach(){if(source!=null)source.updatedHands-=Capture;source=null;lastCaptureTime=double.NegativeInfinity;ClearFrames();}
        void OnDisable()=>Detach();
    }
}
#endif
