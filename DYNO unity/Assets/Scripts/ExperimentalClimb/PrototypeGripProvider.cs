#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
namespace SuperVision.ExperimentalClimb
{
    // Adapted from the local prototype's ClimbCore: nearest contact, validated input,
    // and exit-before-reacquire. Uses teammate-owned surfaces instead of point radii.
    public sealed class PrototypeGripProvider : IClimbGripProvider
    {
        readonly ClimbPrototypeSettings settings;
        readonly string[] status={"WAIT", "WAIT"};
        readonly float[] nearestDistance={float.PositiveInfinity,float.PositiveInfinity};
        public string Status(int hand)=>status[hand];
        public float NearestDistance(int hand)=>nearestDistance[hand];
        readonly int[] held = { -1, -1 };
        readonly ClimbRelease[] reasons = new ClimbRelease[2];
        readonly HashSet<int>[] blocked = { new HashSet<int>(), new HashSet<int>() };
        public PrototypeGripProvider(ClimbPrototypeSettings settings) { settings.Validate(); this.settings=settings; }
        public int Held(int hand) => held[hand];
        public ClimbRelease LastRelease(int hand) => reasons[hand];
        public void Release(int hand, ClimbRelease cause)
        {
            // Intentional pause releases ownership without requiring surface exit.
            // Existing tracking-loss/discontinuity blocks remain intact.
            if(held[hand]>=0 && cause!=ClimbRelease.Paused) blocked[hand].Add(held[hand]);
            held[hand]=-1; reasons[hand]=cause;
            if(cause==ClimbRelease.SupportChanged)status[hand]="OTHER HAND SUPPORT";
            if(cause==ClimbRelease.ExcessSlack)status[hand]="CONTACT LOST";
        }
        public void Suspend() { for(int h=0;h<2;h++) Release(h,ClimbRelease.Paused); }
        float Padding(IClimbContacts contacts, int hold) => contacts is ExperimentalClimbRun run
            ? run.ContactPaddingFor(hold) : settings.contactPadding;
        float Slack(IClimbContacts contacts, int hold) => contacts is ExperimentalClimbRun run
            ? run.GripSlackFor(hold) : settings.maximumGripSlack;
        public void Step(int hand, ClimbHandFrame frame, ClimbMotion motion, IClimbContacts contacts)
        {
            nearestDistance[hand]=float.PositiveInfinity;
            if(!frame.tracked) { status[hand]="TRACKING LOST"; Release(hand,ClimbRelease.TrackingLost); return; }
            if(!motion.valid) { status[hand]="STABILIZING / INPUT GAP";Release(hand,ClimbRelease.Discontinuity); return; }
            foreach(int id in new List<int>(blocked[hand]))
                if(id>=contacts.Count || contacts.Distance(id,frame.contact)>Padding(contacts,id)+settings.exitMargin) blocked[hand].Remove(id);
            if(!settings.autoGrab && (!frame.gripKnown || !frame.squeezed)) { status[hand]="SQUEEZE REQUIRED";Release(hand,ClimbRelease.Relaxed); return; }
            if(held[hand]>=0) { status[hand]="HELD #"+(held[hand]+1);if(contacts.Distance(held[hand],frame.contact)>Slack(contacts,held[hand])) Release(hand,ClimbRelease.ExcessSlack); return; }
            int candidate=-1; float nearest=settings.contactPadding;bool blockedNear=false;
            status[hand]="CONTACT TOO FAR";
            for(int i=0;i<contacts.Count;i++)
            {
                if (contacts is ExperimentalClimbRun run && !run.AcceptsHand(i,hand)) continue;
                float distance=contacts.Distance(i,frame.contact);
                nearestDistance[hand]=UnityEngine.Mathf.Min(nearestDistance[hand],distance);
                if(blocked[hand].Contains(i)&&distance<=Padding(contacts,i))blockedNear=true;
                if(!blocked[hand].Contains(i) && distance<=Padding(contacts,i) && distance<=nearest) { candidate=i;nearest=distance; }
            }
            if(candidate>=0) { held[hand]=candidate; reasons[hand]=ClimbRelease.None;status[hand]="HELD #"+(candidate+1); }
            else if(blockedNear)status[hand]="MOVE AWAY TO REGRAB";
        }
    }
}
#endif
