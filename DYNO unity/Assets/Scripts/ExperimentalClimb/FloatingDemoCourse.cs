#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using SuperVision.ReachData;

namespace SuperVision.ExperimentalClimb
{
    public enum DemoTerrain { None, Islands, Cliff }

    public sealed class FloatingReachInput
    {
        readonly AssumedReachRegionReader.PreparedQueries queries;
        public Result Input { get; }
        public int Hand { get; }
        public List<Vector3> PreparationPalms { get; } = new();

        public bool UsesExampleLayout { get; }
        readonly bool mirrorLayout;

        public static FloatingReachInput ForMeasuredCourse(Result measured, int hand, System.Func<string> readExample)
        {
            var arm = measured.AffectedArm;
            if (hand < 0) return new FloatingReachInput(measured);
            if ((measured.affectedSide == "left" ? 0 : 1) != hand)
                throw new System.InvalidOperationException("측정한 손이 일치하지 않습니다.");
            if (measured.workflowStatus == "completed" && arm?.workflowStatus == "completed" &&
                arm.assumedRegion?.status == "insufficient")
                return new FloatingReachInput(ReachWorkspaceReader.Read(readExample()), hand);
            return new FloatingReachInput(measured);
        }

        internal sealed class UnsupportedTransition : System.InvalidOperationException
        {
            public UnsupportedTransition(int a, int b) : base($"환측에서 지원되는 부유석 연결이 부족합니다 ({a + 1} → {b + 1}).") { }
        }

        public static FloatingReachInput PrepareMeasuredCourse(Result input, int hand, bool longReach,
            System.Func<string> readExample, System.Threading.CancellationToken cancellation)
        {
            var reach = ForMeasuredCourse(input, hand, readExample);
            try { reach.PrepareCourses(longReach, cancellation); }
            catch (UnsupportedTransition) when (hand >= 0 && !reach.UsesExampleLayout)
            {
                cancellation.ThrowIfCancellationRequested();
                reach = new FloatingReachInput(ReachWorkspaceReader.Read(readExample()), hand);
                reach.PrepareCourses(longReach, cancellation);
            }
            return reach;
        }

        public FloatingReachInput(Result input) : this(input, null) { }

        FloatingReachInput(Result input, int? exampleHand)
        {
            var arm = input?.GetArm(input.affectedSide);
            if (input?.workflowStatus != "completed" || input.frame == null ||
                arm?.workflowStatus != "completed" || arm.assumedRegion?.status != "partialCandidate")
                throw new System.InvalidOperationException("완료된 환측 도달 범위와 증폭 경계가 필요합니다.");
            Input = input;
            int sourceHand = input.affectedSide == "left" ? 0 : 1;
            Hand = exampleHand ?? sourceHand;
            UsesExampleLayout = exampleHand.HasValue;
            mirrorLayout = Hand != sourceHand;
            queries = new AssumedReachRegionReader.PreparedQueries(arm.assumedRegion);
            var center = Flip(arm.assumedRegion.center.Vector);
            PreparationPalms.Add(center);
            foreach (var node in arm.assumedRegion.nodes)
                foreach (float fraction in new[] { .40f, .65f, .85f })
                {
                    var point = Vector3.Lerp(center, Flip(node.position.Vector), fraction);
                    if (Supports(point)) PreparationPalms.Add(point);
                }
        }

        readonly Dictionary<(bool Long, bool Main, bool Final, bool Stone), FloatingDemoCourse> courses = new();
        public void PrepareCourses(bool longReach, System.Threading.CancellationToken cancellation)
        {
            foreach (var key in new[] {
                (longReach, false, false, false), (longReach, true, false, false),
                (longReach, true, true, false), (longReach, true, false, true)
            })
            {
                cancellation.ThrowIfCancellationRequested();
                courses.Add(key, new FloatingDemoCourse(key.Item1, key.Item2, key.Item3, key.Item4, this, cancellation));
            }
        }

        public FloatingDemoCourse PreparedCourse(bool longReach, bool main = false, bool final = false, bool stone = false)
        {
            if (!courses.TryGetValue((longReach, main, final, stone), out var course))
                throw new System.InvalidOperationException("부유섬 배치 사전 계산이 완료되지 않았습니다.");
            return course;
        }

        Vector3 Flip(Vector3 point) => new Vector3(mirrorLayout ? -point.x : point.x, point.y, -point.z);
        public Vector3 LayoutDirection(Vector3 direction) => mirrorLayout ? new Vector3(-direction.x, direction.y, direction.z) : direction;

        public bool Supports(Vector3 point) =>
            queries.Query(Flip(point), Input.frame.id).State == "assumedReachable";
    }

    public sealed class FloatingDemoCourse : IClimbLayout
    {
        // Two short traverses before the launcher, then a reachable ladder or a jump shortcut.
        static readonly Vector2[] TutorialLine = {
            new(-.05f,-.24f), new(.10f,-.04f), new(.18f,.24f),
            new(-.09f,.45f), new(.12f,.77f), new(-.22f,.99f), new(.08f,1.38f),
            new(.19f,1.84f), new(-.02f,2.01f), new(-.19f,2.20f),
            new(-.09f,2.53f), new(.13f,2.82f), new(.06f,3.05f)
        };
        static readonly int[] GroupSizes = {5,2,4,3,7,2,3,5,4,2,6,3,2,4,5,3,6,4,3,5,2,4,6};
        readonly List<FloatingClimbFace> faces = new();
        public IReadOnlyList<FloatingClimbFace> Faces => faces;
        readonly int[] groups;
        readonly bool[] challenge;
        readonly Vector3[] translations;
        public bool MainCourse { get; }
        readonly bool approachStone;
        public const float ApproachStoneRise=.6f;
        public bool FinalIsland { get; }
        public int StartMetres => FinalIsland ? 10 : 0;
        public bool LongReach { get; }
        public FloatingReachInput ReachPlan { get; }
        public List<(int A, int B, int Hand, float SupportedLength, Vector3 Start)> PersonalizedTransitions { get; } = new();
        public const float JumpDeck = 1.65f;
        public const float Depth = .46f;
        public int HandFor(int hold)
        {
            if (approachStone || hold < 0 || hold >= Count) return -1;
            if (!MainCourse) return RequiredHand(hold);
            if (challenge[hold]) return -1;
            return hold % 8 == 1 ? 0 : hold % 8 == 2 ? 1 : -1;
        }
        public static int RequiredHand(int hold) => hold >= 3 && hold <= 6 ? (hold - 3) % 2 : -1;
        public bool Purple(int hold) => MainCourse && challenge[hold];
        public static Color HoldColor(int hand) => hand == 0 ? new Color(.10f,.65f,.85f) :
            hand == 1 ? new Color(1f,.52f,.16f) : HoldIvory;
        public static readonly Color HoldIvory = new Color32(232,223,200,255);
        public int Seed => 871;
        public int Count => groups.Length;
        public Pose this[int i]
        {
            get
            {
                var face = faces[groups[i]];
                return face.HoldPose(i - face.First);
            }
        }
        public float GoalHeight => this[Count-1].position.y - this[0].position.y;
        public Bounds Bounds { get; }
        public List<CliffFacet> Facets { get; } = new List<CliffFacet>();
        public CliffFacet FacetFor(int i) => Facets[groups[i]];
        public FloatingClimbFace FaceFor(int hold) => faces[groups[hold]];
        public Vector3 TranslationFor(int hold) => translations[hold];
        public FloatingDemoCourse(bool longReach=false,bool mainCourse=false,bool finalIsland=false,bool approachStone=false, FloatingReachInput reachPlan=null, System.Threading.CancellationToken cancellation=default)
        {
            this.approachStone=approachStone;
            LongReach=longReach;
            ReachPlan=reachPlan;
            MainCourse=mainCourse; FinalIsland=finalIsland;
            var holds=new Pose[approachStone ? 3 : mainCourse ? (finalIsland ? 34 : 30) : TutorialLine.Length];
            groups=new int[holds.Length];
            challenge=new bool[Count];
            translations = new Vector3[Count];
            var ranges = new List<(int First, int Count)>();
            int first=0;
            var rng=new System.Random(Seed+StartMetres);
            float height=.04f;
            while(first<Count)
            {
                int g=ranges.Count;
                int count=mainCourse ? Mathf.Min(Count-first,GroupSizes[g%GroupSizes.Length]) : Count;
                float bias=.15f*Mathf.Sin(g*1.64f);
                float depth=Depth+(mainCourse ? .042f*Mathf.Sin(g*.91f) : 0);
                if(mainCourse && g%3==2) challenge[first-1]=challenge[first]=true;
                for(int j=0;j<count;j++)
                {
                    int i=first+j;
                    Vector2 point;
                    if(mainCourse)
                    {
                        if(i>0) height+=.20f+.16f*(float)rng.NextDouble()+(j==0 ? .055f : 0);
                        float x=bias+.085f*Mathf.Sin(i*1.81f);
                        if(HandFor(i)==0) x=-.08f-Mathf.Abs(x)*.65f;
                        if(HandFor(i)==1) x=.08f+Mathf.Abs(x)*.65f;
                        point=new Vector2(x,height);
                    }
                    else point=TutorialLine[i];
                    holds[i]=new Pose(new Vector3(point.x,point.y,depth),Quaternion.identity);
                    groups[i]=g;
                }
                ranges.Add((first,count));
                first+=count;
            }
            if(mainCourse)
            {
                float scale=(approachStone ? ApproachStoneRise : FinalIsland ? 10f : 8.8f-ApproachStoneRise)/(holds[Count-1].position.y - holds[0].position.y);
                foreach(var f in ranges)
                    for(int i=f.First;i<f.First+f.Count;i++)
                    {
                        var pos=holds[i].position;
                        pos.y=.04f+(pos.y-.04f)*scale;
                        if(reachPlan == null && longReach && challenge[f.First] && f.First>0 && f.First+f.Count<Count && groups[f.First]%3==2) pos.y+=.075f;
                        holds[i]=new Pose(pos,Quaternion.identity);
                    }
            }
            if (MainCourse && ReachPlan != null)
                PlacePersonalizedTransitions(holds, ranges, cancellation);
            string stage = approachStone ? "Approach" : FinalIsland ? "Upper" : "Lower";
            foreach (var range in ranges)
            {
                string rock = MainCourse ? $"FloatingRocks/{stage}{faces.Count:D2}" : "FloatingRocks/Tutorial";
                var face = new FloatingClimbFace(holds, range.First, range.Count, rock);
                faces.Add(face);
                Facets.Add(face.Mount);
            }
            var bounds=new Bounds(this[0].position,Vector3.zero);
            foreach(var pose in holds) bounds.Encapsulate(pose.position);
            Bounds=bounds;
        }

        void PlacePersonalizedTransitions(Pose[] holds, List<(int First, int Count)> ranges, System.Threading.CancellationToken cancellation)
        {
            for (int group = 1; group < ranges.Count; group++)
            {
                int b = ranges[group].First;
                if (!challenge[b] || group % 3 != 2) continue;
                int a = b - 1;
                var anchor = holds[a].position;
                var direction = PersonalizedCourse.AuthoredDirections[
                    (PersonalizedTransitions.Count + (FinalIsland ? 2 : 0)) % PersonalizedCourse.AuthoredDirections.Length];
                direction = ReachPlan.LayoutDirection(direction);
                // The floating stage has no fixed pull stop. Register its A anchor to
                // the closest viable measured palm in X/Z at the planning stage.
                float bestFit = float.PositiveInfinity;
                float length = 0, supported = 0;
                Vector3 start = default;
                foreach (var palm in ReachPlan.PreparationPalms)
                {
                    cancellation.ThrowIfCancellationRequested();
                    float fit = (palm.x-anchor.x)*(palm.x-anchor.x) + (palm.z-anchor.z)*(palm.z-anchor.z);
                    if (fit > bestFit) continue;
                    float ray = PersonalizedCourse.SupportedRayLength(palm, direction, ReachPlan.Supports);
                    float reserved = ray * PersonalizedCourse.ChallengeFraction - PersonalizedCourse.BoundaryReserve;
                    if (reserved * direction.y < .10f || (fit == bestFit && reserved <= length)) continue;
                    bestFit = fit;
                    supported = ray;
                    length = reserved;
                    start = palm;
                }
                if (length <= 0)
                    throw new FloatingReachInput.UnsupportedTransition(a, b);
                Vector3 offset = anchor + direction * length - holds[b].position;
                // Translate whole groups and preserve all later authored gaps.
                for (int index = b; index < Count; index++)
                {
                    holds[index] = new Pose(holds[index].position + offset, holds[index].rotation);
                    translations[index] += offset;
                }
                PersonalizedTransitions.Add((a, b, ReachPlan.Hand, supported, start));
            }
        }

        public Mesh BuildIslands(float summit)
        {
            if (MainCourse) return FloatingRockLibrary.Assemble(this);

            var mesh = UnityEngine.Object.Instantiate(Resources.Load<Mesh>(Faces[0].RockResource));
            const float authoredFloor = -1.15f;
            const float authoredSummit = 3.50f;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            float scale = (summit - authoredFloor) / (authoredSummit - authoredFloor);
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i].y = authoredFloor + (vertices[i].y - authoredFloor) * scale;
                normals[i].y /= scale;
                normals[i] = normals[i].normalized;
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
#endif
