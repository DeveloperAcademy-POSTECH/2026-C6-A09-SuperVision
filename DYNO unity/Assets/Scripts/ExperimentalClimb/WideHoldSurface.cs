#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Actual front/top triangles, rather than the empty corners of an elongated box.
    public sealed class WideHoldSurface : MonoBehaviour
    {
        readonly List<Vector3> triangles=new List<Vector3>();
        Bounds bounds;
        public float HorizontalContactPadding { get; set; }
        public void Initialize(OrientedHoldContact contact)
        {
            triangles.Clear();
            bounds=contact.LocalBounds;
            foreach(var f in GetComponentsInChildren<MeshFilter>()) {
                var renderer=f.GetComponent<Renderer>();
                if(renderer==null || !renderer.enabled || f.sharedMesh==null)continue;
                var vertices=f.sharedMesh.vertices;var indices=f.sharedMesh.triangles;
                for(int i=0;i<indices.Length;i+=3) {
                    var a=transform.InverseTransformPoint(f.transform.TransformPoint(vertices[indices[i]]));
                    var b=transform.InverseTransformPoint(f.transform.TransformPoint(vertices[indices[i+1]]));
                    var c=transform.InverseTransformPoint(f.transform.TransformPoint(vertices[indices[i+2]]));
                    var n=Vector3.Cross(b-a,c-a).normalized;
                    if(n.z>-.1f && n.y<.3f)continue;
                    triangles.Add(a);triangles.Add(b);triangles.Add(c);
                }
            }
            if(triangles.Count==0)throw new System.InvalidOperationException("Wide hold has no front/top grip surface");
        }
        public float Distance(Vector3 world)
        {
            var p=transform.InverseTransformPoint(world);
            float broad=Vector3.Distance(world,transform.TransformPoint(bounds.ClosestPoint(p)));
            if(broad>.2f)return broad; // Beyond every grip/exit threshold.
            float best=float.PositiveInfinity;
            for(int i=0;i<triangles.Count;i+=3)
            {
                best=Mathf.Min(best,(p-Closest(p,triangles[i],triangles[i+1],triangles[i+2])).sqrMagnitude);
                if (HorizontalContactPadding<=0) continue;
                float extension=HorizontalContactPadding/Mathf.Abs(transform.lossyScale.x);
                var left=p-Vector3.right*extension;
                var right=p+Vector3.right*extension;
                best=Mathf.Min(best,(left-Closest(left,triangles[i],triangles[i+1],triangles[i+2])).sqrMagnitude);
                best=Mathf.Min(best,(right-Closest(right,triangles[i],triangles[i+1],triangles[i+2])).sqrMagnitude);
            }
            return Mathf.Sqrt(best)*Mathf.Abs(transform.lossyScale.x); // Holder scale is uniform.
        }
        public Vector3 SurfacePoint(Vector3 worldPoint)
        {
            return transform.TransformPoint(NearestLocalPoint(transform.InverseTransformPoint(worldPoint)));
        }

        public Vector3 FrontPoint(float fraction)
        {
            // Probe the real surface at the requested horizontal region, useful to input previews.
            var p=bounds.center;p.x=Mathf.Lerp(bounds.min.x,bounds.max.x,fraction);p.z=bounds.min.z;
            return transform.TransformPoint(NearestLocalPoint(p));
        }
        Vector3 NearestLocalPoint(Vector3 p)
        {
            var closest=p;float best=float.PositiveInfinity;
            for(int i=0;i<triangles.Count;i+=3){var q=Closest(p,triangles[i],triangles[i+1],triangles[i+2]);float d=(p-q).sqrMagnitude;if(d<best){best=d;closest=q;}}
            return closest;
        }
        static Vector3 Closest(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
        {
            var ab=b-a;var ac=c-a;var ap=p-a;float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);
            if(d1<=0 && d2<=0)return a;
            var bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);if(d3>=0 && d4<=d3)return b;
            float vc=d1*d4-d3*d2;if(vc<=0 && d1>=0 && d3<=0)return a+ab*(d1/(d1-d3));
            var cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);if(d6>=0 && d5<=d6)return c;
            float vb=d5*d2-d1*d6;if(vb<=0 && d2>=0 && d6<=0)return a+ac*(d2/(d2-d6));
            float va=d3*d6-d5*d4;if(va<=0 && d4-d3>=0 && d5-d6>=0)return b+(c-b)*((d4-d3)/(d4-d3+d5-d6));
            float denominator=va+vb+vc;
            if(Mathf.Abs(denominator)<1e-15f)return a;
            return a+ab*(vb/denominator)+ac*(vc/denominator);
        }
    }
}
#endif
