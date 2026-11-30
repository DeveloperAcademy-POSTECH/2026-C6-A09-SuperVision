#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using SuperVision.ReachData;
namespace SuperVision.ExperimentalClimb
{
    public interface IClimbLayout {
        int Seed {get;} int Count {get;} Pose this[int index] {get;}
        Bounds Bounds {get;} float GoalHeight {get;}
        List<CliffFacet> Facets {get;} CliffFacet FacetFor(int hold);
    }
    [Serializable]
    public sealed class CourseStep {
        public int Hold;
        public int Hand=-1;
        public float DepartureHeight;
        public CourseStep(int hold,float height){Hold=hold;DepartureHeight=height;}
    }
    public enum ReachDirection { Up, UpForward, Forward, AuthoredVector }
    [Serializable]
    public sealed class ChallengePair {
        public int A, B, Preparation, RecommendedHand;
        public ReachDirection Direction;
        public Vector3 PreparationEnd, Target;
        public Vector3 UnitDirection; public float SupportedRayLength;
        public float MinimumExtra, PlannedExtra, SurfaceExtra;
        public int[] Recovery=new int[0];
        public Vector3[] RecoveryStarts=new Vector3[0];
        public string DirectionLabel => UnitDirection.sqrMagnitude>.5f ? (UnitDirection.x>.2f?"RIGHT + UP":UnitDirection.x<-.2f?"LEFT + UP":"UP") + (UnitDirection.z>.1f?" + FAR":UnitDirection.z<-.1f?" + NEAR":"") : Direction==ReachDirection.Up ? "UP" : Direction==ReachDirection.UpForward ? "UP+FWD" : "FWD";
        public float ReferenceHeight;
        public bool Completed;
    }
    public sealed class ChallengeGate {
        public readonly ChallengePair[] Pairs;
        public ChallengeGate(ChallengePair[] pairs) { Pairs=pairs; }
        public bool Complete => Pairs.All(p=>p.Completed);
        public ChallengePair Current => Pairs.FirstOrDefault(p=>!p.Completed);
        public event Action<int,int> Acquired;
        // Only the current target is required. A is guidance, never an acquisition gate.
        public void Acquire(int hold,int hand=-1) {
            var p=Current;
            if(p==null||p.B!=hold)return;
            p.Completed=true;Acquired?.Invoke(hold,hand);
        }
    }
    // No new reach inference: candidates only use supported triangles of the existing assumed region.
    // Ratios and spacing are experimental, not clinical ROM or comfort thresholds.
    public sealed partial class PersonalizedCourse : IClimbLayout {
        public int Seed {get;}
        public int Count=>positions.Count;
        public Pose this[int index]=>new Pose(positions[index],Quaternion.identity);
        public Bounds Bounds {get;private set;}
        public float GoalHeight {get;private set;}
        public List<CliffFacet> Facets {get;}=new List<CliffFacet>();
        public CliffFacet FacetFor(int hold)=>Facets[hold];
        public readonly List<int> RecommendedHands=new List<int>();
        public readonly List<Vector3> LocalTargets=new List<Vector3>();
        public readonly List<float> ArrivalHeights=new List<float>();
        public readonly List<int> RequiredChallenges=new List<int>();
        public readonly List<float> LocalEndHeights=new List<float>();
        public readonly List<int[]> ChoiceRows=new List<int[]>();
        // Example connected routes for verification; runtime never requires these sequences.
        public readonly List<CourseStep> PrimaryRoute=new List<CourseStep>();
        public readonly List<CourseStep> AlternateRoute=new List<CourseStep>();
        public readonly List<string> Evidence=new List<string>();
        public readonly List<Vector3> positions=new List<Vector3>();
        public readonly ChallengePair[] Pairs;
        public readonly float EndHeight;
        public readonly Result Input;
        readonly System.Random random;
        readonly Dictionary<Vector3,float>[] ends={new Dictionary<Vector3,float>(),new Dictionary<Vector3,float>()};
        readonly AssumedReachRegionReader.PreparedQueries[] queries=new AssumedReachRegionReader.PreparedQueries[2];
        // Prototype values, not clinical thresholds. Direction refers to the fixed measurement frame.
        public const float OrdinaryFraction=.55f, ChallengeFraction=.92f;
        public const float ContactAllowance=.11f; // Conservative diagonal of fitted XY half-widths plus contact padding.
        public static Vector3 DirectionAxis(ReachDirection d) => d==ReachDirection.Up ? Vector3.up : d==ReachDirection.UpForward ? new Vector3(0,1,1).normalized : d==ReachDirection.Forward ? Vector3.forward : throw new ArgumentException("Authored direction requires its stored unit vector");
        public static bool MatchesDirection(Vector3 delta,ReachDirection d) => delta.sqrMagnitude>.000001f&&Vector3.Angle(delta,DirectionAxis(d))<=22f;
        sealed class TargetOption { public Vector3 Target,Preparation; public float MinimumExtra; }

        public const float RecoveryReach=.26f, MinimumChallengePull=.24f;
        public float PullLimitFor(int hold) => Mathf.Min(positions[hold].y-LocalEndHeights[hold],runtimePullCaps.TryGetValue(hold,out float cap)?cap:float.PositiveInfinity);
        readonly Dictionary<int,float> runtimePullCaps=new Dictionary<int,float>();
        public bool IsAvailable(int hold) => Pairs.Take(RequiredChallenges[hold]).All(p=>p.Completed);
        Vector3 Endpoint(Vector3 point) => new Vector3(point.x,EndHeight,point.z);
        static Vector3 Flip(Vector3 p)=>new Vector3(p.x,p.y,-p.z);
        public PersonalizedCourse(Result input,int seed,float endHeight) {
            if(input?.schemaVersion==2)
                throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("이번 측정은 환측 한쪽 자료입니다. A/B 실험은 양손 자료가 필요하므로 타이틀에서 더미 데이터로 테스트해 주세요.", "This result covers only the affected side. Select test data for the two-hand A/B course."));
            if(input==null||input.workflowStatus!="completed"||input.frame==null||
                input.arms.Any(a=>a.workflowStatus!="completed"||a.assumedRegion?.status!="partialCandidate"))
                throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("양손 측정 자료가 부족합니다. 측정을 짧게 재확인해 주세요.", "The measurement has too little data for both hands. Please measure again."));
            if(float.IsNaN(endHeight)||endHeight>-.15f||endHeight<-.65f)throw new ArgumentException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("명치 기준 높이를 다시 맞춰 주세요.", "Set the chest reference height again."));
            Input=input;Seed=seed;EndHeight=endHeight;random=new System.Random(seed);
            var easy=new List<Vector3>[2];var recovery=new List<Vector3>[2];
            for(int h=0;h<2;h++) {
                queries[h]=new AssumedReachRegionReader.PreparedQueries(Input.GetArm(h==0?"left":"right").assumedRegion);
                easy[h]=new List<Vector3>();
                foreach(float fraction in new[]{.35f,.45f,.55f,.65f,.75f})easy[h].AddRange(Candidates(h,fraction,.12f,false));
                easy[h]=easy[h].Distinct().ToList();
                recovery[h]=new List<Vector3>();
                foreach(float fraction in new[]{.35f,.45f,.55f})recovery[h].AddRange(Candidates(h,fraction,.12f));
                if(easy[h].Count==0)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("연결 가능한 일반 홀드가 부족합니다. 양손 측정과 명치 높이를 재확인해 주세요.", "There aren’t enough reachable holds. Check both measurements and chest height."));
            }
            float height=0;var pairs=new List<ChallengePair>();
            // Balanced comparison course: each hand × each direction exactly once.
            var directions=new[]{ReachDirection.Up,ReachDirection.UpForward,ReachDirection.UpForward,ReachDirection.Up};
            for(int set=0;set<directions.Length;set++) {
                int bHand=set%2,aHand=1-bHand;var direction=directions[set];
                var options=DirectionalTargets(bHand,direction);
                var aOptions=Candidates(aHand,OrdinaryFraction);
                if(options.Count==0||aOptions.Count==0)
                    throw new InvalidOperationException((bHand==0?SuperVision.CourseStart.DynoInterfaceLanguage.Text("왼손", "Left hand"):SuperVision.CourseStart.DynoInterfaceLanguage.Text("오른손", "Right hand"))+" "+direction+SuperVision.CourseStart.DynoInterfaceLanguage.Text(" 방향의 도전/준비 경로가 부족합니다. 해당 방향 측정을 재확인해 주세요.", " · Not enough challenge or preparation paths in this direction. Check your measurement."));
                Exception lastFailure=null;bool added=false;int count=Count,routeCount=PrimaryRoute.Count,alternateCount=AlternateRoute.Count,choiceCount=ChoiceRows.Count;
                for(int attempt=0;attempt<400&&!added;attempt++) {
                    Truncate(count);
                    PrimaryRoute.RemoveRange(routeCount,PrimaryRoute.Count-routeCount);
                    AlternateRoute.RemoveRange(alternateCount,AlternateRoute.Count-alternateCount);
                    ChoiceRows.RemoveRange(choiceCount,ChoiceRows.Count-choiceCount);
                    try {
                        float next=height;
                        // Different lengths and depth rhythms, with two valid choices at each arrival.
                        // Shared partial departure heights allow a choice without forcing a full stroke.
                        int rows=new[]{3,4,2,3}[set];
                        for(int row=0;row<rows;row++) {
                            int hand=(row+set)%2;
                            float stride=.12f;
                            var first=easy[hand].Where(p=>p.y-SupportedEnd(hand,p)>=stride+.02f).ToList();
                            var second=easy[1-hand].Where(p=>p.y-SupportedEnd(1-hand,p)>=(row==0?.28f:stride+.02f)).ToList();
                            int main=Add(first,hand,next,set,true,row==rows-1?2:row%3);
                            int alternate=Add(second,1-hand,next,set,true,row==rows-1?2:(row+1)%3);
                            next+=row==rows-1?Mathf.Min(PullLimitFor(main),PullLimitFor(alternate))-next-.01f:
                                (Mathf.Min(PullLimitFor(main),PullLimitFor(alternate))-next)*.75f;
                            PrimaryRoute.Add(new CourseStep(main,next));
                            AlternateRoute.Add(new CourseStep(alternate,next));
                            ChoiceRows.Add(new[]{main,alternate});
                        }
                        // Return from a short, near-body stroke to a supported chest-reaching hold
                        // before the directional setup, leaving room for the low preparation contact.
                        var bridges=easy[aHand].Where(p=>SupportedEnd(aHand,p)<=EndHeight+.00001f).ToList();
                        int bridge=Add(bridges,aHand,next,set,true,2);next=PullLimitFor(bridge);
                        PrimaryRoute.Add(new CourseStep(bridge,next));AlternateRoute.Add(new CourseStep(bridge,next));
                        var option=options[random.Next(options.Count)];
                        int preparation=Add(new List<Vector3>{option.Preparation},bHand,next,set);next=PullLimitFor(preparation);
                        PrimaryRoute.Add(new CourseStep(preparation,next));AlternateRoute.Add(new CourseStep(preparation,next));
                        int a=Add(aOptions,aHand,next,set);
                        float referenceHeight=PullLimitFor(a);
                        if(Enumerable.Range(0,Count).Any(i=>PullLimitFor(i)>referenceHeight+.00001f))
                            throw new InvalidOperationException("Earlier choice could bypass the challenge reach");
                        PrimaryRoute.Add(new CourseStep(a,referenceHeight-.01f));AlternateRoute.Add(new CourseStep(a,referenceHeight-.01f));
                        int b=Add(new List<Vector3>{option.Target},bHand,referenceHeight,set);
                        var start=Endpoint(option.Preparation);
                        // Free hands remain at their physical endpoints while the wall moves.
                        var endpoints=new Vector3[2];endpoints[bHand]=Endpoint(option.Target);
                        endpoints[aHand]=Endpoint(LocalTargets[a]);
                        var recoveryIds=new int[3];var recoveryStarts=new Vector3[3];
                        float recoveryHeight=PullLimitFor(b);
                        PrimaryRoute.Add(new CourseStep(b,recoveryHeight));AlternateRoute.Add(new CourseStep(b,recoveryHeight));
                        for(int row=0;row<3;row++) {
                            int hand=row%2==0?bHand:aHand;var origin=endpoints[hand];
                            var nearby=recovery[hand].Where(p=>Vector3.Distance(p,origin)<=RecoveryReach&&PathSupported(hand,origin,p)).ToList();
                            if(nearby.Count==0)throw new InvalidOperationException("No supported recovery connection");
                            recoveryStarts[row]=origin;recoveryIds[row]=Add(nearby,hand,recoveryHeight,set+1);
                            endpoints[hand]=Endpoint(LocalTargets[recoveryIds[row]]);
                            recoveryHeight=PullLimitFor(recoveryIds[row]);
                            PrimaryRoute.Add(new CourseStep(recoveryIds[row],recoveryHeight));AlternateRoute.Add(new CourseStep(recoveryIds[row],recoveryHeight));
                        }
                        pairs.Add(new ChallengePair {A=a,B=b,Preparation=preparation,ReferenceHeight=referenceHeight,RecommendedHand=bHand,
                            Direction=direction,
                            PreparationEnd=start,Target=option.Target,MinimumExtra=option.MinimumExtra,
                            Recovery=recoveryIds,RecoveryStarts=recoveryStarts,
                            PlannedExtra=Vector3.Distance(start,option.Target)-ContactAllowance});
                        height=recoveryHeight;added=true;
                    }catch(InvalidOperationException error){lastFailure=error; /* Retry this block without changing earlier valid placements. */ }
                }
                if(!added)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("도전 홀드의 간격을 확보할 수 없습니다. 측정과 명치 높이를 재확인해 주세요.", "The challenge holds are too close together. Check your measurement and chest height."),lastFailure);
            }
            for(int row=0;row<2;row++) {
                int id=Add(easy[row%2],row%2,height,pairs.Count,true,row);
                height=PullLimitFor(id);PrimaryRoute.Add(new CourseStep(id,height));AlternateRoute.Add(new CourseStep(id,height));
            }
            // When the chosen alternative can cover two rises, omit the intermediate ordinary row.
            // Check support at the later arrival as well as the complete source stroke.
            for(int n=0;n+2<AlternateRoute.Count;n++) {
                var step=AlternateRoute[n];var omitted=AlternateRoute[n+1];var following=AlternateRoute[n+2];
                if(!ChoiceRows.Any(row=>row.Contains(step.Hold))||!ChoiceRows.Any(row=>row.Contains(omitted.Hold)))continue;
                float end=omitted.DepartureHeight;
                var alternatives=ChoiceRows.First(v=>v.Contains(step.Hold));
                int source=alternatives.OrderByDescending(PullLimitFor).First();
                if(PullLimitFor(source)<end+.005f)continue;
                int h=RecommendedHands[following.Hold];
                var point=positions[following.Hold]-Vector3.up*end;
                if(queries[h].Query(Flip(point),Input.frame.id).State!="assumedReachable")continue;
                step.Hold=source;step.DepartureHeight=end;AlternateRoute.RemoveAt(n+1);
            }
            Pairs=pairs.ToArray();GoalHeight=height;
            // Sort mounting facets by wall height; preserve independent example routes through the remap.
            var order=Enumerable.Range(0,Count).OrderBy(i=>positions[i].y).ToArray();
            var oldPositions=positions.ToArray();var oldHands=RecommendedHands.ToArray();var oldTargets=LocalTargets.ToArray();var oldHeights=ArrivalHeights.ToArray();
            var oldRequired=RequiredChallenges.ToArray();var oldEvidence=Evidence.ToArray();var oldEnds=LocalEndHeights.ToArray();
            var remap=new int[Count];
            for(int i=0;i<Count;i++){int old=order[i];remap[old]=i;positions[i]=oldPositions[old];RecommendedHands[i]=oldHands[old];LocalTargets[i]=oldTargets[old];ArrivalHeights[i]=oldHeights[old];RequiredChallenges[i]=oldRequired[old];Evidence[i]=oldEvidence[old];LocalEndHeights[i]=oldEnds[old];}
            foreach(var step in PrimaryRoute.Concat(AlternateRoute))step.Hold=remap[step.Hold];
            for(int r=0;r<ChoiceRows.Count;r++)ChoiceRows[r]=ChoiceRows[r].Select(i=>remap[i]).ToArray();
            foreach(var p in Pairs){p.A=remap[p.A];p.B=remap[p.B];p.Preparation=remap[p.Preparation];p.Recovery=p.Recovery.Select(i=>remap[i]).ToArray();}
            var bounds=new Bounds(positions[0],Vector3.zero);
            for(int i=0;i<Count;i++){bounds.Encapsulate(positions[i]);Facets.Add(new CliffFacet(i,1,positions[i]+Vector3.forward*.08f,Vector2.zero,positions[i].y-.06f,positions[i].y+.06f));}
            Bounds=bounds;
        }
        void Truncate(int n) {
            LocalEndHeights.RemoveRange(n,Count-n);
            RequiredChallenges.RemoveRange(n,Count-n);
            positions.RemoveRange(n,Count-n);RecommendedHands.RemoveRange(n,RecommendedHands.Count-n);
            LocalTargets.RemoveRange(n,LocalTargets.Count-n);ArrivalHeights.RemoveRange(n,ArrivalHeights.Count-n);Evidence.RemoveRange(n,Evidence.Count-n);
        }
        List<TargetOption> DirectionalTargets(int hand,ReachDirection direction) {
            var region=Input.GetArm(hand==0?"left":"right").assumedRegion;
            var result=new List<TargetOption>();
            var preparations=new List<Vector3>();
            foreach(float fraction in new[]{.35f,.45f,.55f,.65f})preparations.AddRange(Candidates(hand,fraction,.12f));
            // Direction describes the reach from the chest preparation point, not a ray from the fitted region center.
            // Query measured patches only; require the entire return stroke to the chest plane.
            for(int elevation=0;elevation<=90;elevation+=5)for(int yaw=-25;yaw<=25;yaw+=5) {
                float e=elevation*Mathf.Deg2Rad,y=yaw*Mathf.Deg2Rad;
                var axis=new Vector3(Mathf.Sin(y)*Mathf.Cos(e),Mathf.Sin(e),Mathf.Cos(y)*Mathf.Cos(e));
                var evidence=queries[hand].RadialLimit(Flip(axis));
                if(!evidence.RadialLimit.HasValue)continue;
                float radius=evidence.RadialLimit.Value;
                var center=Flip(region.center.Vector);var target=center+axis*radius*ChallengeFraction;

                float minimum=Mathf.Max(.06f,radius*.18f);
                float pull=target.y-EndHeight;
                if(target.z<.12f||Mathf.Abs(target.x)>.65f||pull<MinimumChallengePull||SupportedEnd(hand,target)>EndHeight+.00001f||SupportedEnd(hand,target+Vector3.up*.01f)>EndHeight+.00001f)continue;
                int accepted=0;
                foreach(var preparation in preparations) {
                    var start=Endpoint(preparation);var delta=target-start;
                    if(!MatchesDirection(delta,direction)||delta.y<.18f||delta.magnitude-ContactAllowance<minimum)continue;
                    var startEvidence=queries[hand].Query(Flip(start),Input.frame.id);
                    if(!startEvidence.RadialLimit.HasValue||startEvidence.RadiusFromCenter.Value>startEvidence.RadialLimit.Value*.72f)continue;
                    bool supported=true;int samples=Mathf.CeilToInt(delta.magnitude/.02f);
                    for(int k=0;k<=samples&&supported;k++)supported=queries[hand].Query(Flip(Vector3.Lerp(start,target,k/(float)samples)),Input.frame.id).State=="assumedReachable";
                    if(!supported)continue;
                    result.Add(new TargetOption{Target=target,Preparation=preparation,MinimumExtra=minimum});
                    if(++accepted>=5)break;
                }
            }
            return result;
        }
        List<Vector3> Candidates(int hand,float fraction,float minimumDepth=.18f,bool chestOnly=true) {
            var r=Input.GetArm(hand==0?"left":"right").assumedRegion;
            var result=new List<Vector3>();
            var directions=new List<Vector3>();
            foreach(var face in r.triangles) {var d=Vector3.zero;foreach(int i in face.indices)d+=(r.nodes[i].position.Vector-r.center.Vector).normalized;directions.Add(d.normalized);}
            for(int elevation=chestOnly?0:-60;elevation<=80;elevation+=10)for(int yaw=-75;yaw<=75;yaw+=15) {
                float e=elevation*Mathf.Deg2Rad,y=yaw*Mathf.Deg2Rad;
                directions.Add(Flip(new Vector3(Mathf.Sin(y)*Mathf.Cos(e),Mathf.Sin(e),Mathf.Cos(y)*Mathf.Cos(e))));
            }
            foreach(var direction in directions) {
                var limit=queries[hand].RadialLimit(direction);
                if(!limit.RadialLimit.HasValue)continue;
                var p=Flip(r.center.Vector+direction.normalized*limit.RadialLimit.Value*fraction);
                if(p.z<minimumDepth||p.y<EndHeight+.13f||Mathf.Abs(p.x)>.65f)continue;
                float end=SupportedEnd(hand,p);
                if(p.y-end<.13f||(chestOnly&&end>EndHeight+.00001f))continue;
                result.Add(p);
            }
            return result;
        }
        // Stop before the first unsupported sample; never bridge holes in the measured patches.
        // Fixed at generation, so releasing/regrabbing cannot renew the allowance.
        float SupportedEnd(int hand,Vector3 point) {
            if(ends[hand].TryGetValue(point,out float cached))return cached;
            float result=point.y;
            if(point.y>EndHeight&&queries[hand].Query(Flip(point),Input.frame.id).State=="assumedReachable") {
                int samples=Mathf.CeilToInt((point.y-EndHeight)/.005f);
                for(int i=1;i<=samples;i++) {
                    float y=Mathf.Max(EndHeight,point.y-i*.005f);
                    if(queries[hand].Query(Flip(new Vector3(point.x,y,point.z)),Input.frame.id).State!="assumedReachable")break;
                    result=y;
                }
            }
            ends[hand][point]=result;return result;
        }
        bool PathSupported(int hand,Vector3 from,Vector3 to) {
            int samples=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(from,to)/.02f));
            for(int i=0;i<=samples;i++)if(queries[hand].Query(Flip(Vector3.Lerp(from,to,i/(float)samples)),Input.frame.id).State!="assumedReachable")return false;
            return true;
        }
        int Add(List<Vector3> candidates,int hand,float height,int required,bool variety=false,int depthBand=0) {
            if(candidates.Count==0)throw new InvalidOperationException("No supported candidates");
            if(variety) {
                var recent=Enumerable.Range(0,Count).Where(i=>RecommendedHands[i]==hand).Reverse().Take(3).Select(i=>LocalTargets[i]).ToArray();
                // Coarse near/middle/far intent plus novelty, not a repeated left/right lane.
                float depth=new[]{.16f,.30f,.45f}[depthBand];
                candidates=candidates.Select(p=>new {Point=p,Score=-Mathf.Abs(p.z-depth)*2f-Mathf.Abs(p.x)*.25f+
                    (recent.Length==0?0:recent.Min(q=>new Vector2(p.x-q.x,p.z-q.z).magnitude))+(float)random.NextDouble()*.07f})
                    .OrderByDescending(v=>v.Score).Select(v=>v.Point).ToList();
            }
            int start=variety?0:random.Next(candidates.Count);
            for(int n=0;n<candidates.Count;n++) {
                var local=candidates[(start+n)%candidates.Count];var position=local+Vector3.up*height;
                // Separate front-projected mounting footprints as well as 3D contacts.
                // Different depths alone must not permit two holds to share the same rock face.
                if(positions.Any(p=>Vector3.Distance(p,position)<.125f ||
                    (Mathf.Abs(p.x-position.x)<.14f && Mathf.Abs(p.y-position.y)<.11f)))continue;
                positions.Add(position);LocalEndHeights.Add(SupportedEnd(hand,local));RequiredChallenges.Add(required);LocalTargets.Add(local);ArrivalHeights.Add(height);RecommendedHands.Add(hand);Evidence.Add("assumedReachable");return Count-1;
            }
            throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("홀드가 겹쳐 코스를 연결하지 못했습니다. 측정과 기준 높이를 재확인해 주세요.", "Overlapping holds prevented a connected course. Check the measurement and reference height."));
        }
        // Align the final, fitted front contact to the evaluated target. Rebuild the backing facet from the actual back plane.
        public void FitContact(int index,OrientedHoldContact contact,Transform scenery,float overlap) {
            var front=contact.LocalBounds.center;front.z=contact.LocalBounds.min.z;
            var current=scenery.InverseTransformPoint(contact.transform.TransformPoint(front));
            contact.transform.localPosition+=positions[index]-current;
            var back=contact.LocalBounds.center;back.z=contact.LocalBounds.max.z;
            var p=scenery.InverseTransformPoint(contact.transform.TransformPoint(back));p.z-=overlap;
            Facets[index]=new CliffFacet(index,1,p,Vector2.zero,positions[index].y-.06f,positions[index].y+.06f);
            if(contact.Distance(scenery.TransformPoint(positions[index]))>.001f)throw new InvalidOperationException("Final contact mismatch");
            foreach(var pair in Pairs.Where(pair=>pair.B==index)) {
                var axis=(pair.Target-pair.PreparationEnd).normalized;float nearest=float.PositiveInfinity;
                var bounds=contact.LocalBounds;
                for(int c=0;c<8;c++) {
                    var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3((c&1)==0?-1:1,(c&2)==0?-1:1,(c&4)==0?-1:1));
                    var point=scenery.InverseTransformPoint(contact.transform.TransformPoint(corner))-Vector3.up*pair.ReferenceHeight;
                    nearest=Mathf.Min(nearest,Vector3.Dot(point-pair.PreparationEnd,axis));
                }
                pair.SurfaceExtra=nearest-.025f;
                if(pair.SurfaceExtra+.001f<pair.MinimumExtra)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("도전 홀드의 실제 잡기 표면이 너무 가깝습니다. 코스를 재확인해 주세요.", "The surfaces of the challenge holds are too close. Check the course."));
            }
        }
    }
}
#endif
