#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // Metres in the fixed course frame. Geometry remains owned by the rope view.
    public sealed class RopeClimbMotor
    {
        public const float BottomLength = .16f;
        public static float BottomCenterOffset(float pitch) => -(pitch + BottomLength) * .5f;
        public static float TopLength(float pitch) => pitch*.5f+.02f;
        public static float TopCenterOffset(float pitch) => (pitch+TopLength(pitch))*.5f;
        readonly int count;
        readonly float pitch;
        Vector3 wrist, contactOffset;
        double sampleTime, releasedSince = -1;
        float strokeStart, strokeWristY;
        public float Ascent { get; private set; }
        public int Climbed => Math.Min(count, (int)Math.Floor((Ascent + .000001f) / pitch));
        public int Hand { get; private set; } = -1;
        public int Target { get; private set; } = -1;
        public int LastHand { get; private set; } = -1;
        public bool Complete => Climbed == count;
        public RopeClimbMotor(int count, float pitch)
        {
            if(count<1 || !Finite(pitch) || pitch<=0)throw new ArgumentOutOfRangeException();
            this.count=count;this.pitch=pitch;
        }
        static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
        static bool Finite(Vector3 p)=>Finite(p.x)&&Finite(p.y)&&Finite(p.z);
        static bool Fresh(ClimbHandFrame f,double now)=>f.tracked&&Finite(f.wrist)&&Finite(f.contact)&&now>=f.sourceTime&&now-f.sourceTime<=.12;
        public void Release(){Hand=Target=-1;sampleTime=0;releasedSince=-1;}
        public void Reset(){Release();Ascent=0;LastHand=-1;}
        // The two end segments are targets, not extra ascent steps.
        Vector3 Anchor(int target,Func<int,Vector3> point) => target==count
            ? point(0)+Vector3.up*BottomCenterOffset(pitch) : target==count+1
            ? point(count-1)+Vector3.up*TopCenterOffset(pitch) : point(target);
        Vector3 EndContact(int target,Vector3 contact,Func<int,Vector3> point) {
            var center=Anchor(target,point);
            float length=target==count ? BottomLength : TopLength(pitch);
            return center+Vector3.up*Mathf.Clamp(contact.y-center.y,-length*.5f,length*.5f);
        }
        bool Near(ClimbHandFrame f,double now,Func<int,Vector3> point)
        {
            if(!Fresh(f,now))return false;
            for(int i=Math.Max(0,Climbed-1);i<Math.Min(count,Climbed+2);i++)
                if(Vector3.Distance(f.contact,point(i))<=.14f)return true;
            return (Climbed==0 && Vector3.Distance(f.contact,EndContact(count,f.contact,point))<=.14f) ||
                (Climbed>=count-2 && Vector3.Distance(f.contact,EndContact(count+1,f.contact,point))<=.14f);
        }
        // In climbing order the bottom end precedes knot zero and the top follows the last knot.
        int RopeOrder(int target) => target == count ? -1 : target;
        bool TryAcquire(int hand, ClimbHandFrame frame, double now, Func<int,Vector3> point)
        {
            if (hand == LastHand || !Fresh(frame, now)) return false;
            int minimumOrder = Hand < 0 ? -1 : RopeOrder(Target) + 1;
            int nearest = -1;
            float distance = .085f;
            Vector3 offset = Vector3.zero;

            for (int target = Climbed; target < count + 2; target++)
            {
                if (RopeOrder(target) < minimumOrder) continue;
                if (target < count && target > Climbed + 1) continue;
                if (target == count && Climbed != 0) continue;
                if (target == count + 1 && Climbed < count - 2) continue;

                var anchor = Anchor(target, point);
                var touch = target < count ? anchor : EndContact(target, frame.contact, point);
                float separation = Vector3.Distance(frame.contact, touch);
                if (separation > distance) continue;
                nearest = target;
                distance = separation;
                offset = touch - anchor;
            }
            if (nearest < 0) return false;

            Hand = hand;
            Target = nearest;
            contactOffset = offset;
            wrist = frame.wrist;
            sampleTime = frame.sourceTime;
            strokeStart = Ascent;
            strokeWristY = wrist.y;
            return true;
        }
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now,Func<int,Vector3> point)
        {
            if(Complete)return;
            if(Hand<0)
            {
                if(LastHand>=0&&!Near(left,now,point)&&!Near(right,now,point))
                {
                    if(releasedSince<0)releasedSince=now;
                    if(now-releasedSince>=.25)LastHand=-1;
                }
                else releasedSince=-1;
                if (!TryAcquire(0, left, now, point))
                    TryAcquire(1, right, now, point);
                return;
            }

            int other = 1 - Hand;
            if (TryAcquire(other, other == 0 ? left : right, now, point))
                return;

            var hand=Hand==0?left:right;
            if(!Fresh(hand,now)){Release();return;}
            if(hand.sourceTime==sampleTime)return;
            double gap=hand.sourceTime-sampleTime;
            var delta=wrist-hand.wrist;wrist=hand.wrist;sampleTime=hand.sourceTime;
            if(gap<=0||gap>.12||delta.magnitude>.15f||delta.magnitude/gap>2.5){Release();return;}
            // Only a new lowest wrist position earns travel; relaxing never rolls progress back.
            float end=count*pitch;
            float nextAscent=Mathf.Clamp(Math.Max(Ascent,strokeStart+strokeWristY-hand.wrist.y),strokeStart,end);
            // Compare against the knot after this sample moves the rope, not last frame geometry.
            var nextKnot=Anchor(Target,point)+contactOffset+Vector3.down*(nextAscent-Ascent);
            if(Vector3.Distance(hand.contact,nextKnot)>.14f){Release();return;}
            Ascent=nextAscent;
            if(Ascent<end-.0001f)return;
            Ascent=end;LastHand=Hand;Release();
        }
    }
}
#endif
