#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Local bounds rotate with the fitted holder. No world-axis AABB contact expansion.
    public sealed class OrientedHoldContact : MonoBehaviour
    {
        public Bounds LocalBounds { get; private set; }
        public WideHoldSurface Surface { get; private set; }
        public void UseMeshSurface()
        {
            Surface = gameObject.AddComponent<WideHoldSurface>();
            Surface.Initialize(this);
            Surface.HorizontalContactPadding = .012f;
        }
        public void Fit()
        {
            bool found=false;Bounds bounds=default;
            foreach(var filter in GetComponentsInChildren<MeshFilter>(true)) {
                var renderer=filter.GetComponent<Renderer>();
                // Intro presentation uses forceRenderingOff, so the selected mesh remains
                // enabled for fitting. Ignore intentionally disabled alternate variants.
                if(filter.sharedMesh==null || renderer==null || !renderer.enabled || !filter.gameObject.activeInHierarchy)continue;
                var b=filter.sharedMesh.bounds;
                for(int c=0;c<8;c++) {
                    var p=b.center+Vector3.Scale(b.extents,new Vector3((c&1)==0?-1:1,(c&2)==0?-1:1,(c&4)==0?-1:1));
                    p=transform.InverseTransformPoint(filter.transform.TransformPoint(p));
                    if(!found){bounds=new Bounds(p,Vector3.zero);found=true;}else bounds.Encapsulate(p);
                }
            }
            if(!found)throw new System.InvalidOperationException("Visible hold mesh missing");
            LocalBounds=bounds;
        }
        public float Distance(Vector3 worldPoint)
        {
            if (Surface != null) return Surface.Distance(worldPoint);
            var closest=LocalBounds.ClosestPoint(transform.InverseTransformPoint(worldPoint));
            return Vector3.Distance(worldPoint,transform.TransformPoint(closest));
        }
        public void Mount(CliffFacet facet,Transform frame,float overlap)
        {
            // Every point on the holder's local back plane shares the facet's normal.
            var back=LocalBounds.center;back.z=LocalBounds.max.z;
            var point=frame.InverseTransformPoint(transform.TransformPoint(back));
            var position=transform.localPosition;
            position.z+=facet.Depth(point.x,point.y)+overlap-point.z;
            transform.localPosition=position;
        }
    }
}
#endif
