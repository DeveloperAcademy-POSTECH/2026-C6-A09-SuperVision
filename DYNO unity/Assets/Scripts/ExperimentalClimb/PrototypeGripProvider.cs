#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
namespace SuperVision.ExperimentalClimb
{
    // Adapted from the local prototype's ClimbCore: nearest contact, fast rejection,
    // and exit-before-reacquire. Uses teammate-owned surfaces instead of point radii.
    public sealed class PrototypeGripProvider : IClimbGripProvider
    {
        readonly ClimbPrototypeSettings settings;
        readonly int[] held = { -1, -1 };
        readonly ClimbRelease[] reasons = new ClimbRelease[2];
        readonly HashSet<int>[] blocked = { new HashSet<int>(), new HashSet<int>() };
        public PrototypeGripProvider(ClimbPrototypeSettings settings) { settings.Validate(); this.settings=settings; }
        public int Held(int hand) => held[hand];
        public ClimbRelease LastRelease(int hand) => reasons[hand];
        public void Release(int hand, ClimbRelease cause)
        {
            // Intentional pause releases ownership without requiring surface exit.
            // Existing safety blocks (fast pull, tracking loss, etc.) remain intact.
            if(held[hand]>=0 && cause!=ClimbRelease.Paused) blocked[hand].Add(held[hand]);
            held[hand]=-1; reasons[hand]=cause;
        }
        public void Suspend() { for(int h=0;h<2;h++) Release(h,ClimbRelease.Paused); }
        public void Step(int hand, ClimbHandFrame frame, ClimbMotion motion, IClimbContacts contacts)
        {
            if(!frame.tracked) { Release(hand,ClimbRelease.TrackingLost); return; }
            if(!motion.valid) { Release(hand,ClimbRelease.Discontinuity); return; }
            foreach(int id in new List<int>(blocked[hand]))
                if(id>=contacts.Count || contacts.Distance(id,frame.contact)>settings.contactPadding+settings.exitMargin) blocked[hand].Remove(id);
            // The entire fast frame is rejected before it can earn movement or a new grab.
            if(motion.downSpeed>=settings.fastPullSpeed) { Release(hand,ClimbRelease.FastPull); return; }
            if(!settings.autoGrab && (!frame.gripKnown || !frame.squeezed)) { Release(hand,ClimbRelease.Relaxed); return; }
            if(held[hand]>=0) { if(contacts.Distance(held[hand],frame.contact)>settings.maximumGripSlack) Release(hand,ClimbRelease.ExcessSlack); return; }
            int candidate=-1; float nearest=settings.contactPadding;
            for(int i=0;i<contacts.Count;i++)
            {
                float distance=contacts.Distance(i,frame.contact);
                if(!blocked[hand].Contains(i) && distance<=nearest) { candidate=i;nearest=distance; }
            }
            if(candidate>=0) { held[hand]=candidate; reasons[hand]=ClimbRelease.None; }
        }
    }
}
#endif
