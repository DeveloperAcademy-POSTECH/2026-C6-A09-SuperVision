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
        readonly Pose[] holds;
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
        // Kind follows PickupPreview.Kind (0 time, 1 score). Measured is true when the
        // affected arm's measured range set the item's lateral position and depth.
        public List<(Vector3 Position, int Kind, bool Measured)> PickupPlacements { get; } = new();
        public const float PickupFraction = .8f, PickupDiameter = .10f, PickupClearance = .015f;
        // Depth behind the grip plane: a share of the measured front-to-back hand range.
        public const float PickupDepthFraction = .3f, PickupMaximumDepth = .18f, PickupMinimumDepth = .04f, PickupUnmeasuredDepth = .10f;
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
            hand == 1 ? new Color(1f,.52f,.16f) : HoldBeige;
        public static readonly Color HoldLime = new Color32(184,255,0,255);
        public static readonly Color HoldBeige = new Color32(145,133,116,255);
        public int Seed => 871;
        public int Count => holds.Length;
        public Pose this[int i] => holds[i];
        public float GoalHeight => holds[Count-1].position.y - holds[0].position.y;
        public Bounds Bounds { get; }
        public List<CliffFacet> Facets { get; } = new List<CliffFacet>();
        public CliffFacet FacetFor(int i) => Facets[groups[i]];
        public Vector3 TranslationFor(int hold) => translations[hold];
        public FloatingDemoCourse(bool longReach=false,bool mainCourse=false,bool finalIsland=false,bool approachStone=false, FloatingReachInput reachPlan=null, System.Threading.CancellationToken cancellation=default)
        {
            this.approachStone=approachStone;
            LongReach=longReach;
            ReachPlan=reachPlan;
            MainCourse=mainCourse; FinalIsland=finalIsland;
            holds=new Pose[approachStone ? 3 : mainCourse ? (finalIsland ? 34 : 30) : TutorialLine.Length];
            groups=new int[Count];
            challenge=new bool[Count];
            translations = new Vector3[Count];
            int first=0;
            var rng=new System.Random(Seed+StartMetres);
            float height=.04f;
            while(first<Count)
            {
                int g=Facets.Count;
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
                Facets.Add(new CliffFacet(first,count,holds[first].position,Vector2.zero,0,0));
                first+=count;
            }
            if(mainCourse)
            {
                float scale=(approachStone ? ApproachStoneRise : FinalIsland ? 10f : 8.8f-ApproachStoneRise)/GoalHeight;
                foreach(var f in Facets)
                    for(int i=f.First;i<f.First+f.Count;i++)
                    {
                        var pos=holds[i].position;
                        pos.y=.04f+(pos.y-.04f)*scale;
                        if(reachPlan == null && longReach && challenge[f.First] && f.First>0 && f.First+f.Count<Count && groups[f.First]%3==2) pos.y+=.075f;
                        holds[i]=new Pose(pos,Quaternion.identity);
                    }
            }
            if (MainCourse && ReachPlan != null)
                PlacePersonalizedTransitions(cancellation);
            for(int g=0;g<Facets.Count;g++)
            {
                var f=Facets[g];
                Facets[g]=new CliffFacet(f.First,f.Count,this[f.First].position,Vector2.zero,
                    this[f.First].position.y-.09f,this[f.First+f.Count-1].position.y+.07f);
            }
            if (MainCourse && !approachStone) PlacePickups(cancellation);
            var bounds=new Bounds(this[0].position,Vector3.zero);
            foreach(var pose in holds) bounds.Encapsulate(pose.position);
            Bounds=bounds;
        }

        // One item inside each vertical gap between two stones: above the lower stone's
        // grass and behind the grip plane. Purple A→B gaps carry no item.
        //
        // The measured region ends near the grip plane (holds are taken with the amplified
        // glove), so "inside the region" cannot decide depth: it is always false behind a
        // hold. Depth is instead a share of the measured front-to-back hand range, capped by
        // the room under the upper stone. ReachAmplificationLink offers each item to the
        // amplifier as a target, exactly like a hold.
        void PlacePickups(System.Threading.CancellationToken cancellation)
        {
            var side = (ReachPlan?.Hand ?? 1) == 0 ? Vector3.left : Vector3.right;
            float reachDepth = PickupUnmeasuredDepth;
            if (ReachPlan != null && ReachPlan.PreparationPalms.Count > 1)
            {
                float near = float.PositiveInfinity, far = float.NegativeInfinity;
                foreach (var palm in ReachPlan.PreparationPalms) { near = Mathf.Min(near, palm.z); far = Mathf.Max(far, palm.z); }
                reachDepth = Mathf.Min(PickupMaximumDepth, (far - near) * PickupDepthFraction);
            }
            for (int group = 0; group + 1 < Facets.Count; group++)
            {
                var lower = Facets[group]; var upper = Facets[group + 1];
                int b = upper.First, a = b - 1;
                float gap = upper.Bottom - lower.Top;
                if (challenge[b] || gap <= 0) continue;
                var anchor = holds[a].position;
                // Keep the item between both stones' grip edges (BuildIslands seats each
                // near edge at least 10 cm beyond its outermost hold).
                float lowLeft = float.PositiveInfinity, lowRight = float.NegativeInfinity, upLeft = lowLeft, upRight = lowRight;
                for (int i = lower.First; i < lower.First + lower.Count; i++) { lowLeft = Mathf.Min(lowLeft, holds[i].position.x); lowRight = Mathf.Max(lowRight, holds[i].position.x); }
                for (int i = upper.First; i < upper.First + upper.Count; i++) { upLeft = Mathf.Min(upLeft, holds[i].position.x); upRight = Mathf.Max(upRight, holds[i].position.x); }
                float left = Mathf.Max(lowLeft, upLeft) - .10f + PickupDiameter * .5f;
                float right = Mathf.Min(lowRight, upRight) + .10f - PickupDiameter * .5f;
                if (left > right) left = right = (left + right) * .5f;
                // Behind its near edge the upper stone's underside falls to its tail:
                // tail / run in BuildIslands is about 1.3 for a broad shelf, .55 otherwise.
                bool broad = upper.Count >= 5 || upper.First + upper.Count == Count;
                float room = gap - PickupDiameter - PickupClearance * 2;
                float depth = Mathf.Min(reachDepth, room / (broad ? 1.3f : .55f));

                Vector3 palm = anchor; bool hasPalm = false; float bestFit = float.PositiveInfinity;
                if (ReachPlan != null)
                    foreach (var candidate in ReachPlan.PreparationPalms)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        float fit = (candidate.x-anchor.x)*(candidate.x-anchor.x) + (candidate.z-anchor.z)*(candidate.z-anchor.z);
                        if (fit >= bestFit) continue;
                        bestFit = fit; palm = candidate; hasPalm = true;
                    }
                float lateral = hasPalm
                    ? Mathf.Max(0, PersonalizedCourse.SupportedRayLength(palm, side, ReachPlan.Supports) * PickupFraction - PersonalizedCourse.BoundaryReserve)
                    : 0;
                var position = new Vector3(Mathf.Clamp(anchor.x + side.x * lateral, left, right),
                    lower.Top + PickupClearance + PickupDiameter * .5f, anchor.z + depth);
                // Too low a gap to go behind the edge: sit in the opening itself.
                if (depth < PickupMinimumDepth) { position.z = anchor.z; position.y = (lower.Top + upper.Bottom) * .5f; }
                PickupPlacements.Add((position, PickupPlacements.Count % 2, hasPalm));
            }
        }

        void PlacePersonalizedTransitions(System.Threading.CancellationToken cancellation)
        {
            for (int group = 1; group < Facets.Count; group++)
            {
                int b = Facets[group].First;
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
            if (MainCourse) return FloatingRockLibrary.Assemble(this, approachStone ? "Approach" : FinalIsland ? "Upper" : "Lower");

            var mesh = UnityEngine.Object.Instantiate(Resources.Load<Mesh>("FloatingRocks/Tutorial"));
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
