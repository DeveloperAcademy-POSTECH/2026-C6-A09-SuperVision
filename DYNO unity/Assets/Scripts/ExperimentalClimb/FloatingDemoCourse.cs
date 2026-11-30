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
        public float ChallengeExtraRise { get; }
        public List<Vector3> PreparationPalms { get; } = new();

        public bool UsesExampleLayout { get; }
        readonly bool mirrorLayout;

        public static FloatingReachInput ForMeasuredCourse(Result measured, int hand, System.Func<string> readExample, float demoExtraRise = .20f)
        {
            var arm = measured.AffectedArm;
            if (hand < 0) return new FloatingReachInput(measured, demoExtraRise);
            const float directMeasuredRise = FloatingDemoCourse.DefaultChallengeExtraRise;
            if ((measured.affectedSide == "left" ? 0 : 1) != hand)
                throw new System.InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("측정한 손이 일치하지 않습니다.", "The measured hand doesn’t match the selected hand."));
            if (measured.workflowStatus == "completed" && arm?.workflowStatus == "completed" &&
                arm.assumedRegion?.status == "insufficient")
                return new FloatingReachInput(ReachWorkspaceReader.Read(readExample()), hand, directMeasuredRise);
            return new FloatingReachInput(measured, directMeasuredRise);
        }

        internal sealed class UnsupportedTransition : System.InvalidOperationException
        {
            public UnsupportedTransition(int a, int b) : base(SuperVision.CourseStart.DynoInterfaceLanguage.Text($"환측에서 지원되는 부유석 연결이 부족합니다 ({a + 1} → {b + 1}).", $"No supported island connection for the affected side ({a + 1} → {b + 1}).")) { }
        }

        public static FloatingReachInput PrepareMeasuredCourse(Result input, int hand, bool longReach,
            System.Func<string> readExample, System.Threading.CancellationToken cancellation, float demoExtraRise = .20f)
        {
            var reach = ForMeasuredCourse(input, hand, readExample, demoExtraRise);
            try { reach.PrepareCourses(longReach, cancellation); }
            catch (UnsupportedTransition) when (hand >= 0 && !reach.UsesExampleLayout)
            {
                cancellation.ThrowIfCancellationRequested();
                reach = new FloatingReachInput(ReachWorkspaceReader.Read(readExample()), hand, reach.ChallengeExtraRise);
                reach.PrepareCourses(longReach, cancellation);
            }
            return reach;
        }

        public FloatingReachInput(Result input, float challengeExtraRise = .20f) : this(input, null, challengeExtraRise) { }

        FloatingReachInput(Result input, int? exampleHand, float challengeExtraRise)
        {
            var arm = input?.GetArm(input.affectedSide);
            if (input?.workflowStatus != "completed" || input.frame == null ||
                arm?.workflowStatus != "completed" || arm.assumedRegion?.status != "partialCandidate")
                throw new System.InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("완료된 환측 도달 범위와 증폭 경계가 필요합니다.", "A completed affected-side measurement and reach boundary are needed."));
            if (float.IsNaN(challengeExtraRise) || float.IsInfinity(challengeExtraRise) || challengeExtraRise < 0)
                throw new System.ArgumentOutOfRangeException(nameof(challengeExtraRise));
            Input = input;
            ChallengeExtraRise = challengeExtraRise;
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
                throw new System.InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("부유섬 배치 사전 계산이 완료되지 않았습니다.", "The island layout hasn’t finished preparing."));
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
        public bool HasRopeArrival => MainCourse && !approachStone;
        public const float ApproachStoneRise=.6f;
        // User-selected game spacing beyond the measured target; not measured reach evidence.
        public const float DefaultChallengeExtraRise=.20f;
        public float ChallengeExtraRise => ReachPlan?.ChallengeExtraRise ?? DefaultChallengeExtraRise;
        public static readonly Vector3 DepartureGripOffset=new Vector3(-.13f,.08f,0);
        public bool FinalIsland { get; }
        public int StartMetres => FinalIsland ? 10 : 0;
        public bool LongReach { get; }
        public FloatingReachInput ReachPlan { get; }
        // Start/Target retain measured spacing references; Offset is the applied game B-A.
        // SupportedLength retains the vertical ray before the existing boundary margin.
        public List<(int A, int B, int Hand, float SupportedLength, Vector3 Start, Vector3 Target, Vector3 Offset)> PersonalizedTransitions { get; } = new();
        // Kind follows PickupPreview.Kind (0 time, 1 score). Measured is true when the affected
        // arm's measured range set the lateral position and the depth limit. Position is the
        // planned spot; ExperimentalClimbRun moves it from Entry as deep into the real rock gap
        // as it fits, up to MaxDepth behind the grip plane and between MinY and MaxY. Entry.x is
        // the farthest sideways spot the measured reach supports; any x from HoldX to it may be used.
        public List<(Vector3 Position, int Kind, bool Measured, Vector3 Entry, float MaxDepth, float MinY, float MaxY, float HoldX)> PickupPlacements { get; } = new();
        public const float PickupFraction = .92f, PickupDiameter = .10f, PickupClearance = .015f;
        // Deepest an item may sit behind the grip plane. The amplified glove passes the measured
        // boundary by at most (Gmax − 1) × the reach, so this share of the measured front-to-back
        // hand range is as deep as the paretic hand can still take it.
        public const float PickupDepthFraction = .4f, PickupMaximumDepth = .30f, PickupMinimumDepth = .04f, PickupUnmeasuredDepth = .12f;
        public const float PickupEntryForward = .06f;
        // Clocks in the whole climb: two on the lower islands, one on the upper. Other gaps hold stars.
        public int PickupClocks => FinalIsland ? 1 : 2;
        public const float JumpDeck = 1.65f;
        public const float Depth = .46f;
        public int HandFor(int hold)
        {
            if (approachStone || hold < 0 || hold >= Count) return -1;
            if (!MainCourse) return RequiredHand(hold);
            if (challenge[hold]) return -1;
            // Video review: change hand/color without moving the authored route.
            if (!FinalIsland && hold == 12) return 1; // Lower #13
            if (FinalIsland && hold == 15) return 0;  // Upper #16
            if (FinalIsland && hold == 27) return 1;  // Upper #28
            return PlacementHand(hold);
        }
        int PlacementHand(int hold) => approachStone || challenge[hold] ? -1 : hold % 8 == 1 ? 0 : hold % 8 == 2 ? 1 : -1;
        public static int RequiredHand(int hold) => hold == 8 || hold == 10 ? 1 :
            hold == 9 ? 0 : hold >= 3 && hold <= 6 ? (hold - 3) % 2 : -1;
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
                        if(PlacementHand(i)==0) x=-.08f-Mathf.Abs(x)*.65f;
                        if(PlacementHand(i)==1) x=.08f+Mathf.Abs(x)*.65f;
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
            if (approachStone)
            {
                // The departure grip sits above and beside the rope, clear of its collars.
                var top=holds[Count-1];
                top.position+=DepartureGripOffset;
                holds[Count-1]=top;
            }
            if (MainCourse && ReachPlan != null)
                PlacePersonalizedTransitions(cancellation);
            if (MainCourse) RaiseChallengeArrivals();
            if (FinalIsland && PersonalizedTransitions.Count > 0)
            {
                // Keep the final landing centered on the fixed view. Move both sides
                // of its incoming purple pair, so their vertical link stays intact.
                var last = PersonalizedTransitions[PersonalizedTransitions.Count - 1];
                int centerFrom = Facets[groups[last.A]].First;
                var offset = Vector3.left * translations[Count - 1].x;
                for (int i = centerFrom; i < Count; i++)
                {
                    holds[i] = new Pose(holds[i].position + offset, holds[i].rotation);
                    translations[i] += offset;
                }
            }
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

        // One item for each vertical gap between two stones, on the affected side of the lower
        // stone's last hold. Purple A→B gaps carry no item.
        //
        // The measured region ends near the grip plane (holds are taken with the amplified
        // glove), so "inside the region" cannot decide depth: it is always false behind a
        // hold. Depth is limited by a share of the measured front-to-back hand range instead.
        // The rocks are authored meshes that only exist on the main thread, so this plans the
        // entry point and limits; ExperimentalClimbRun fits the item into the real gap.
        // ReachAmplificationLink offers each item to the amplifier as a target, like a hold.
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
                if (challenge[b] || holds[b].position.y - holds[a].position.y <= PickupDiameter) continue;
                var anchor = holds[a].position;
                // Keep the item between both stones' outermost holds.
                float lowLeft = float.PositiveInfinity, lowRight = float.NegativeInfinity, upLeft = lowLeft, upRight = lowRight;
                for (int i = lower.First; i < lower.First + lower.Count; i++) { lowLeft = Mathf.Min(lowLeft, holds[i].position.x); lowRight = Mathf.Max(lowRight, holds[i].position.x); }
                for (int i = upper.First; i < upper.First + upper.Count; i++) { upLeft = Mathf.Min(upLeft, holds[i].position.x); upRight = Mathf.Max(upRight, holds[i].position.x); }
                float left = Mathf.Max(lowLeft, upLeft) - .10f + PickupDiameter * .5f;
                float right = Mathf.Min(lowRight, upRight) + .10f - PickupDiameter * .5f;
                if (left > right) left = right = (left + right) * .5f;

                Vector3 palm = anchor; bool hasPalm = false; float bestFit = float.PositiveInfinity;
                if (ReachPlan != null)
                    foreach (var candidate in ReachPlan.PreparationPalms)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        float fit = (candidate.x-anchor.x)*(candidate.x-anchor.x) + (candidate.z-anchor.z)*(candidate.z-anchor.z);
                        if (fit >= bestFit) continue;
                        bestFit = fit; palm = candidate; hasPalm = true;
                    }
                // Sideways: as far toward the affected side as the measured region supports.
                float lateral = hasPalm
                    ? Mathf.Max(0, PersonalizedCourse.SupportedRayLength(palm, side, ReachPlan.Supports) * PickupFraction - PersonalizedCourse.BoundaryReserve)
                    : 0;
                float x = Mathf.Clamp(anchor.x + side.x * lateral, left, right);
                float middle = (holds[a].position.y + holds[b].position.y) * .5f;
                var entry = new Vector3(x, middle, anchor.z - PickupEntryForward);
                // Without a rock mesh to fit against (Editor checks) the item stays at the opening.
                PickupPlacements.Add((new Vector3(x, middle, anchor.z), 1, hasPalm, entry, reachDepth, holds[a].position.y, holds[b].position.y, Mathf.Clamp(anchor.x, left, right)));
            }
            // Spread the clocks evenly over this stage's gaps.
            int clocks = Mathf.Min(PickupClocks, PickupPlacements.Count);
            for (int k = 0; k < clocks; k++)
            {
                int index = Mathf.Min(PickupPlacements.Count - 1, (int)((k + .5f) * PickupPlacements.Count / clocks));
                var placement = PickupPlacements[index]; placement.Kind = 0; PickupPlacements[index] = placement;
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
                // A is the authored support reference, not an opposite-arm measurement.
                // Search connected vertical slices of the affected region. Never project a
                // diagonal maximum onto Y, bridge unknown samples, or change X/Z after testing B.
                float bestFit = float.PositiveInfinity;
                float length = 0, supported = 0;
                Vector3 start = default;
                foreach (var palm in ReachPlan.PreparationPalms)
                {
                    cancellation.ThrowIfCancellationRequested();
                    float down = PersonalizedCourse.SupportedRayLength(palm, Vector3.down, ReachPlan.Supports);
                    var lower = palm + Vector3.down * Mathf.Max(0, down - PersonalizedCourse.BoundaryReserve);
                    float ray = PersonalizedCourse.SupportedRayLength(lower, Vector3.up, ReachPlan.Supports);
                    float reserved = ray * PersonalizedCourse.ChallengeFraction - PersonalizedCourse.BoundaryReserve;
                    float fit = (lower.x-anchor.x)*(lower.x-anchor.x) + (lower.z-anchor.z)*(lower.z-anchor.z);
                    if (reserved < .10f || reserved < length || (reserved == length && fit >= bestFit)) continue;
                    // Recheck the exact retained target, including the fractional margin.
                    if (!ReachPlan.Supports(lower + Vector3.up * reserved)) continue;
                    bestFit = fit;
                    supported = ray;
                    length = reserved;
                    start = lower;
                }
                if (length <= 0)
                    throw new FloatingReachInput.UnsupportedTransition(a, b);
                // Register authored A to the measured start for spacing only, as before.
                // Camera/HMD registration and the climb motor remain untouched.
                Vector3 applied = Vector3.up * length;
                Vector3 target = start + applied;
                Vector3 offset = anchor + applied - holds[b].position;
                // Translate whole groups and preserve all later authored gaps.
                for (int index = b; index < Count; index++)
                {
                    holds[index] = new Pose(holds[index].position + offset, holds[index].rotation);
                    translations[index] += offset;
                }
                PersonalizedTransitions.Add((a, b, ReachPlan.Hand, supported, start, target, applied));
            }
        }

        void RaiseChallengeArrivals()
        {
            var rise = Vector3.up * ChallengeExtraRise;
            for (int group = 1; group < Facets.Count; group++)
            {
                int b = Facets[group].First;
                if (!challenge[b] || group % 3 != 2) continue;
                for (int i = b; i < Count; i++)
                {
                    holds[i] = new Pose(holds[i].position + rise, holds[i].rotation);
                    translations[i] += rise;
                }
                for (int i = 0; i < PersonalizedTransitions.Count; i++)
                {
                    var pair = PersonalizedTransitions[i];
                    if (pair.B != b) continue;
                    pair.Offset += rise; // Keep measured Start/Target and SupportedLength intact.
                    PersonalizedTransitions[i] = pair;
                }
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
            return TutorialRockTrim.Cut(mesh, 1f);
        }
    }
}
#endif
