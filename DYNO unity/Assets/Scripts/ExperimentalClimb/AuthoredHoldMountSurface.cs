#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // The rendered rock can protrude beyond its layout facet. Seat new hold backs
    // against that geometry instead of burying thin models in the nominal plane.
    sealed class AuthoredHoldMountSurface : IDisposable
    {
        readonly Mesh mesh;
        readonly MeshCollider probe;
        readonly Transform frame;

        public AuthoredHoldMountSurface(FloatingDemoCourse route, Transform scenery)
        {
            frame = scenery;
            mesh = route.BuildIslands(route.Bounds.max.y + .45f);
            var root = new GameObject("Temporary hold mounting probe");
            root.layer = 2;
            root.transform.SetParent(frame,false);
            probe = root.AddComponent<MeshCollider>();
            probe.sharedMesh = mesh;
        }

        public bool Supports(OrientedHoldContact contact)
        {
            var p=contact.LocalBounds.center;
            p.z=contact.LocalBounds.max.z;
            var world=contact.transform.TransformPoint(p);
            return probe.Raycast(new Ray(world-frame.forward,frame.forward),out _,2);
        }

        public void Seat(OrientedHoldContact contact, float overlap)
        {
            var bounds = contact.LocalBounds;
            float pushOut = 0;
            for (int x = 0; x < 3; x++)
            {
                for (int y = 0; y < 3; y++)
                {
                    var back = new Vector3(Mathf.Lerp(bounds.min.x,bounds.max.x,x*.5f),
                        Mathf.Lerp(bounds.min.y,bounds.max.y,y*.5f),bounds.max.z);
                    var world = contact.transform.TransformPoint(back);
                    if (!probe.Raycast(new Ray(world-frame.forward,frame.forward),out var hit,2)) continue;
                    float buried = Vector3.Dot(world-hit.point,frame.forward)-overlap;
                    pushOut = Mathf.Max(pushOut,buried);
                }
            }
            contact.transform.position -= frame.forward*pushOut;
            // Close rear gaps without moving the grip sideways/upward or hiding its front.
            float inwardLimit=float.PositiveInfinity;
            float centerGap=0;
            for(int x=0;x<3;x++)for(int y=0;y<3;y++) {
                var back=new Vector3(Mathf.Lerp(bounds.min.x,bounds.max.x,x*.5f),
                    Mathf.Lerp(bounds.min.y,bounds.max.y,y*.5f),bounds.max.z);
                var world=contact.transform.TransformPoint(back);
                if(!probe.Raycast(new Ray(world-frame.forward,frame.forward),out var hit,2))continue;
                var front=back;front.z=bounds.min.z;
                float exposed=Vector3.Dot(hit.point-contact.transform.TransformPoint(front),frame.forward);
                inwardLimit=Mathf.Min(inwardLimit,Mathf.Max(0,exposed-.006f));
                if(x==1 && y==1)centerGap=Vector3.Dot(hit.point-world,frame.forward);
            }
            if(centerGap>0 && !float.IsInfinity(inwardLimit))
                contact.transform.position+=frame.forward*Mathf.Min(centerGap+overlap,inwardLimit);
        }

        public void Dispose()
        {
            probe.enabled = false;
            UnityEngine.Object.Destroy(probe.gameObject);
            UnityEngine.Object.Destroy(mesh);
        }
    }
}
#endif
