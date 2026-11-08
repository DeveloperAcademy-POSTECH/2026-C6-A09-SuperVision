#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    public enum DemoTerrain { None, Islands, Cliff }

    // One authored route shared by the two presentations. All positions use course-local metres.
    public sealed class FloatingDemoCourse : IClimbLayout
    {
        public bool MainCourse { get; }
        public bool LongReach { get; }
        public const float JumpDeck = 1.85f;
        public int HandFor(int hold)
        {
            if (!MainCourse) return RequiredHand(hold);
            return hold % 8 == 1 ? 0 : hold % 8 == 2 ? 1 : -1;
        }
        public static int RequiredHand(int hold) => hold >= 3 && hold <= 6 ? (hold - 3) % 2 : -1;
        public bool Purple(int hold) => MainCourse && (hold % 8 == 3 || hold % 8 == 4);
        public static Color HoldColor(int hand) => hand == 0 ? new Color(.10f,.65f,.85f) :
            hand == 1 ? new Color(1f,.52f,.16f) : HoldIvory;
        public static readonly Color HoldIvory = new Color32(232, 223, 200, 255);
        public int Seed => 871;
        public int Count => MainCourse ? 101 : 19;
        public const float Depth = .46f;
        public Pose this[int i]
        {
            get
            {
                float x = HandFor(i) switch { 0 => -.16f, 1 => .16f, _ => (i % 2 == 0 ? -.12f : .12f) };
                float y = -.24f + i * (MainCourse ? .30f : .26f);
                if (MainCourse && LongReach && i % 8 >= 4 && i < Count-1) y += .08f;
                return new Pose(new Vector3(x,y,Depth), Quaternion.identity);
            }
        }
        public float GoalHeight => this[Count - 1].position.y - this[0].position.y;
        public Bounds Bounds { get; }
        public List<CliffFacet> Facets { get; } = new List<CliffFacet>();
        public CliffFacet FacetFor(int i) => Facets[MainCourse ? i / 4 : 0];
        public FloatingDemoCourse(bool longReach = false, bool mainCourse = false)
        {
            LongReach = longReach; MainCourse = mainCourse;
            var bounds = new Bounds(this[0].position, Vector3.zero);
            for (int i = 1; i < Count; i++) bounds.Encapsulate(this[i].position);
            Bounds = bounds;
            int first = 0;
            while (first < Count)
            {
                int count = MainCourse ? Mathf.Min(4, Count - first) : Count;
                Facets.Add(new CliffFacet(first, count, this[first].position, Vector2.zero,
                    this[first].position.y - .06f, this[first + count - 1].position.y + .06f));
                first += count;
            }
        }

        public Mesh BuildIslands(float summit, bool summitOnly = false)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                indices.Add(vertices.Count); vertices.Add(a);
                indices.Add(vertices.Count); vertices.Add(b);
                indices.Add(vertices.Count); vertices.Add(c);
            }
            foreach (var facet in Facets)
            {
                bool island = !MainCourse || facet.First + facet.Count == Count;
                if (summitOnly && !island) continue;
                var bounds = new Bounds(this[facet.First].position, Vector3.zero);
                for (int i = 1; i < facet.Count; i++) bounds.Encapsulate(this[facet.First+i].position);
                float left = island ? -.56f : bounds.min.x - .13f;
                float right = island ? .56f : bounds.max.x + .13f;
                float bottom = MainCourse ? bounds.min.y - .095f : -1.18f;
                float top = summitOnly ? summit : island ? Mathf.Max(summit,bounds.max.y+.07f) : bounds.max.y + .07f;
                float mid = (left + right) * .5f;
                float back = island ? 1.55f : .42f;
                // Clockwise silhouette as seen in XY. The front is flat at the mounting plane.
                var front = new[] {
                    new Vector3(left+.06f,top,Depth), new Vector3(right-.05f,top,Depth),
                    new Vector3(right,top-.08f,Depth), new Vector3(right-.025f,bottom+.06f,Depth),
                    new Vector3(mid+.04f,bottom,Depth), new Vector3(left+.025f,bottom+.035f,Depth),
                    new Vector3(left,(top+bottom)*.5f,Depth)
                };
                var rear = new Vector3[front.Length];
                for (int i=0;i<rear.Length;i++)
                {
                    var v = front[i];
                    rear[i] = new Vector3(mid+(v.x-mid)*1.16f, i<2 ? top : v.y-.07f,
                        Depth+back*(i%2==0 ? .90f : 1f));
                }
                var nose = new Vector3(mid,(top+bottom)*.5f,Depth);
                var spine = new Vector3(mid,nose.y,Depth+back*1.13f);
                for (int i=0;i<front.Length;i++)
                {
                    int j=(i+1)%front.Length;
                    Triangle(nose,front[i],front[j]);
                    Triangle(front[j],front[i],rear[i]);
                    Triangle(front[j],rear[i],rear[j]);
                    Triangle(spine,rear[j],rear[i]);
                }
            }
            var mesh = new Mesh { name = "Authored climbing terrain" };
            mesh.SetVertices(vertices); mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
#endif
