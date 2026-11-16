#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    static class LongHoldPlacement
    {
        public const float Clearance=.065f;

        public static void Resolve(ExperimentalClimbRun run,ClimbBackdropView wall)
        {
            if (!(run.Layout is FloatingDemoCourse route) || wall.TutorialHold==null) return;
            var frame=run.MovingRoot;
            var ordinary=new List<Bounds>();
            foreach (var hold in run.Holds)
                ordinary.Add(InFrame(hold.GetComponent<OrientedHoldContact>(),frame));
            var bar=wall.TutorialHold;
            var contact=bar.GetComponent<OrientedHoldContact>();
            var initial=bar.transform.position;
            if (Clear(InFrame(contact,frame),ordinary)) return;
            var offsets=new List<Vector3>();
            for (int x=-6;x<=6;x++)
                for (int y=-60;y<=60;y++) offsets.Add(new Vector3(x*.08f,y*.01f,0));
            offsets.Sort((a,b)=>a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            using (var rock=new AuthoredHoldMountSurface(route,frame))
            {
                foreach (var offset in offsets)
                {
                    bar.transform.position=initial+frame.TransformVector(offset);
                    if (!Clear(InFrame(contact,frame),ordinary) || !rock.Supports(contact)) continue;
                    rock.Seat(contact,.008f);
                    if (!Clear(InFrame(contact,frame),ordinary)) continue;
                    Debug.Log("LONG_HOLD_SEPARATED "+run.name+" offset="+offset);
                    return;
                }
            }
            bar.transform.position=initial;
            Debug.LogWarning("No separated jump hold position found for "+run.name);
        }

        static bool Clear(Bounds bar,List<Bounds> ordinary)
        {
            foreach (var hold in ordinary)
            {
                var delta=bar.center-hold.center;
                var gap=new Vector3(Mathf.Max(0,Mathf.Abs(delta.x)-bar.extents.x-hold.extents.x),
                    Mathf.Max(0,Mathf.Abs(delta.y)-bar.extents.y-hold.extents.y),
                    Mathf.Max(0,Mathf.Abs(delta.z)-bar.extents.z-hold.extents.z));
                if (gap.sqrMagnitude<Clearance*Clearance) return false;
            }
            return true;
        }

        static Bounds InFrame(OrientedHoldContact contact,Transform frame)
        {
            var b=contact.LocalBounds;
            var result=new Bounds(frame.InverseTransformPoint(contact.transform.TransformPoint(b.min)),Vector3.zero);
            for (int i=0;i<8;i++)
            {
                var p=new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z);
                result.Encapsulate(frame.InverseTransformPoint(contact.transform.TransformPoint(p)));
            }
            return result;
        }
    }
}
#endif
