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
    public enum ReachDirection { Up, UpForward, Forward }
    [Serializable]
    public sealed class ChallengePair {
        public int A, B, Preparation, RecommendedHand;
        public ReachDirection Direction;
        public Vector3 ReferenceCenter, PreparationEnd, Target;
        public float MinimumExtra, PlannedExtra, SurfaceExtra;
        public float ExitPull;
        public int[] Recovery=new int[0];
        public Vector3[] RecoveryStarts=new Vector3[0];
        public string DirectionLabel => Direction==ReachDirection.Up ? "UP" : Direction==ReachDirection.UpForward ? "UP+FWD" : "FWD";
        public float Cap, AStart, APullProgress;
        public bool AReady;
        public bool Completed;
    }
    public sealed class ChallengeGate {
        public readonly ChallengePair[] Pairs;
        public ChallengeGate(ChallengePair[] pairs) { Pairs=pairs; }
        public float Limit => Pairs.Where(p=>!p.Completed).Select(p=>p.Cap).DefaultIfEmpty(float.PositiveInfinity).Min();
        public bool Complete => Pairs.All(p=>p.Completed);
        public ChallengePair Current => Pairs.FirstOrDefault(p=>!p.Completed);
        // Ordinary holds cannot spend the ascent reserved for the active A stroke.
        public float LimitFor(int hold) => Pairs.Where(p=>!p.Completed)
            .Select(p=>p.AReady||p==Current&&hold==p.A ? p.Cap : p.AStart+p.APullProgress)
            .DefaultIfEmpty(float.PositiveInfinity).Min();
        public void RecordPull(int hold,float before,float after) {
            var p=Current;
            if(p==null||p.A!=hold||p.AReady||after<=before)return;
            p.APullProgress=Mathf.Min(p.Cap-p.AStart,p.APullProgress+Mathf.Max(0,after-Mathf.Max(before,p.AStart)));
            if(p.APullProgress>=p.Cap-p.AStart-.0001f && after>=p.Cap-.0001f) {
                p.AReady=true;Prepared?.Invoke(p);
            }
        }
        public event Action<int,int> Acquired;
        public event Action<ChallengePair> Prepared;
        public event Action<int> EarlyB;
        // Called on a new grip only: holding B early never auto-completes when A becomes ready.
        public void Acquire(int hold,int hand=-1) {
            var p=Current;
            if(p==null||p.B!=hold)return;
            if(!p.AReady){EarlyB?.Invoke(hold);return;}
            p.Completed=true;Acquired?.Invoke(hold,hand);
        }
    }
    // No new reach inference: candidates only use supported triangles of the existing assumed region.
    // Ratios and spacing are experimental, not clinical ROM or comfort thresholds.
    public sealed class PersonalizedCourse : IClimbLayout {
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
        public readonly List<string> Evidence=new List<string>();
        public readonly List<Vector3> positions=new List<Vector3>();
        public readonly ChallengePair[] Pairs;
        public readonly float EndHeight;
        public readonly Result Input;
        readonly System.Random random;
        readonly AssumedReachRegionReader.PreparedQueries[] queries=new AssumedReachRegionReader.PreparedQueries[2];
        // Prototype values, not clinical thresholds. Direction refers to the fixed measurement frame.
        public const float OrdinaryFraction=.55f, ChallengeFraction=.92f;
        public const float ContactAllowance=.11f; // Conservative diagonal of fitted XY half-widths plus contact padding.
        public static Vector3 DirectionAxis(ReachDirection d) => d==ReachDirection.Up ? Vector3.up : d==ReachDirection.UpForward ? new Vector3(0,1,1).normalized : Vector3.forward;
        public static bool MatchesDirection(Vector3 delta,ReachDirection d) => delta.sqrMagnitude>.000001f&&Vector3.Angle(delta,DirectionAxis(d))<=22f;
        sealed class TargetOption { public Vector3 Target,Preparation; public float MinimumExtra,ExitPull; }

        public const float RecoveryPull=.12f, RecoveryReach=.26f, MinimumChallengePull=.24f;
        public bool IsAvailable(int hold) => !Pairs.Any(p=>!p.Completed&&p.Recovery.Contains(hold));
        static Vector3 Flip(Vector3 p)=>new Vector3(p.x,p.y,-p.z);
        public PersonalizedCourse(Result input,int seed,float endHeight) {
            if(input?.schemaVersion==2)
                throw new InvalidOperationException("이번 측정은 환측 한쪽 자료입니다. A/B 실험은 양손 자료가 필요하므로 타이틀에서 더미 데이터로 테스트해 주세요.");
            if(input==null||input.workflowStatus!="completed"||input.frame==null||
                input.arms.Any(a=>a.workflowStatus!="completed"||a.assumedRegion?.status!="partialCandidate"))
                throw new InvalidOperationException("양손 측정 자료가 부족합니다. 측정을 짧게 재확인해 주세요.");
            if(float.IsNaN(endHeight)||endHeight>-.15f||endHeight<-.65f)throw new ArgumentException("명치 기준 높이를 다시 맞춰 주세요.");
            Input=input;Seed=seed;EndHeight=endHeight;random=new System.Random(seed);
            var easy=new List<Vector3>[2];var recovery=new List<Vector3>[2];
            for(int h=0;h<2;h++) {
                queries[h]=new AssumedReachRegionReader.PreparedQueries(Input.GetArm(h==0?"left":"right").assumedRegion);
                easy[h]=Candidates(h,OrdinaryFraction,.12f);
                recovery[h]=new List<Vector3>();
                foreach(float fraction in new[]{.35f,.45f,.55f})recovery[h].AddRange(Candidates(h,fraction,RecoveryPull,.12f));
                if(easy[h].Count==0)throw new InvalidOperationException("연결 가능한 일반 홀드가 부족합니다. 양손 측정과 명치 높이를 재확인해 주세요.");
            }
            float height=0;var pairs=new List<ChallengePair>();
            // Balanced comparison course: each hand × each direction exactly once.
            var directions=new[]{ReachDirection.Up,ReachDirection.UpForward,ReachDirection.UpForward,ReachDirection.Up};
            for(int set=0;set<directions.Length;set++) {
                int bHand=set%2,aHand=1-bHand;var direction=directions[set];
                var options=DirectionalTargets(bHand,direction);
                var aOptions=easy[aHand].Where(p=>PullSupported(aHand,p,p.y-EndHeight)).ToList();
                if(options.Count==0||aOptions.Count==0)
                    throw new InvalidOperationException((bHand==0?"왼손":"오른손")+" "+direction+" 방향의 도전/준비 경로가 부족합니다. 해당 방향 측정을 재확인해 주세요.");
                var transition=easy[bHand].Where(p=>PullSupported(bHand,p,.24f)).ToList();
                if(transition.Count==0)throw new InvalidOperationException("도전 사이를 연결할 일반 홀드가 부족합니다. 측정을 재확인해 주세요.");
                bool added=false;int count=Count;
                for(int attempt=0;attempt<400&&!added;attempt++) {
                    Truncate(count);
                    try {
                        Add(transition,bHand,height);
                        Add(easy[aHand],aHand,height+.24f);
                        var option=options[random.Next(options.Count)];
                        int preparation=Add(new List<Vector3>{option.Preparation},bHand,height+.36f);
                        int a=Add(aOptions,aHand,height+.48f);
                        float cap=height+.48f+LocalTargets[a].y-EndHeight;
                        int b=Add(new List<Vector3>{option.Target},bHand,cap);
                        var start=option.Preparation-Vector3.up*.12f;
                        // Plan recovery from each hand's last endpoint, after the B pull moves the wall.
                        var endpoints=new Vector3[2];endpoints[bHand]=option.Target-Vector3.up*option.ExitPull;
                        endpoints[aHand]=LocalTargets[a]-Vector3.up*(LocalTargets[a].y-EndHeight);
                        var recoveryIds=new int[3];var recoveryStarts=new Vector3[3];
                        float recoveryHeight=cap+option.ExitPull;
                        for(int row=0;row<3;row++) {
                            int hand=row%2==0?bHand:aHand;var origin=endpoints[hand];
                            var nearby=recovery[hand].Where(p=>Vector3.Distance(p,origin)<=RecoveryReach&&PathSupported(hand,origin,p)).ToList();
                            if(nearby.Count==0)throw new InvalidOperationException("가까운 회복 홀드 후보가 없습니다.");
                            recoveryStarts[row]=origin;recoveryIds[row]=Add(nearby,hand,recoveryHeight);
                            endpoints[hand]=LocalTargets[recoveryIds[row]]-Vector3.up*RecoveryPull;
                            recoveryHeight+=RecoveryPull;
                        }
                        pairs.Add(new ChallengePair {A=a,B=b,Preparation=preparation,Cap=cap,AStart=height+.48f,RecommendedHand=bHand,
                            Direction=direction,ReferenceCenter=Flip(Input.GetArm(bHand==0?"left":"right").assumedRegion.center.Vector),
                            PreparationEnd=start,Target=option.Target,MinimumExtra=option.MinimumExtra,ExitPull=option.ExitPull,
                            Recovery=recoveryIds,RecoveryStarts=recoveryStarts,
                            PlannedExtra=Vector3.Distance(start,option.Target)-ContactAllowance});
                        height=recoveryHeight;added=true;
                    }catch(InvalidOperationException){ /* Retry this block without changing earlier valid placements. */ }
                }
                if(!added)throw new InvalidOperationException("도전 홀드의 간격을 확보할 수 없습니다. 측정과 명치 높이를 재확인해 주세요.");
            }
            for(int row=0;row<2;row++){Add(easy[row%2],row%2,height);height+=.12f;}
            Pairs=pairs.ToArray();GoalHeight=height;
            // Generation order is climbing order; facet extents enclose neighbours even across lower B targets.
            var order=Enumerable.Range(0,Count).OrderBy(i=>positions[i].y).ToArray();
            var oldPositions=positions.ToArray();var oldHands=RecommendedHands.ToArray();var oldTargets=LocalTargets.ToArray();var oldHeights=ArrivalHeights.ToArray();
            var remap=new int[Count];
            for(int i=0;i<Count;i++){int old=order[i];remap[old]=i;positions[i]=oldPositions[old];RecommendedHands[i]=oldHands[old];LocalTargets[i]=oldTargets[old];ArrivalHeights[i]=oldHeights[old];}
            foreach(var p in Pairs){p.A=remap[p.A];p.B=remap[p.B];p.Preparation=remap[p.Preparation];p.Recovery=p.Recovery.Select(i=>remap[i]).ToArray();}
            var bounds=new Bounds(positions[0],Vector3.zero);
            for(int i=0;i<Count;i++){bounds.Encapsulate(positions[i]);Facets.Add(new CliffFacet(i,1,positions[i]+Vector3.forward*.08f,Vector2.zero,positions[i].y-.06f,positions[i].y+.06f));}
            Bounds=bounds;
        }
        void Truncate(int n) {
            positions.RemoveRange(n,Count-n);RecommendedHands.RemoveRange(n,RecommendedHands.Count-n);
            LocalTargets.RemoveRange(n,LocalTargets.Count-n);ArrivalHeights.RemoveRange(n,ArrivalHeights.Count-n);Evidence.RemoveRange(n,Evidence.Count-n);
        }
        List<TargetOption> DirectionalTargets(int hand,ReachDirection direction) {
            var region=Input.GetArm(hand==0?"left":"right").assumedRegion;
            var result=new List<TargetOption>();
            var preparations=new List<Vector3>();
            foreach(float fraction in new[]{.35f,.45f,.55f,.65f})preparations.AddRange(Candidates(hand,fraction,.12f,.12f));
            // Query the existing measured patches; never extrapolate missing directions.
            for(int elevation=0;elevation<=90;elevation+=5)for(int yaw=-25;yaw<=25;yaw+=5) {
                float e=elevation*Mathf.Deg2Rad,y=yaw*Mathf.Deg2Rad;
                var axis=new Vector3(Mathf.Sin(y)*Mathf.Cos(e),Mathf.Sin(e),Mathf.Cos(y)*Mathf.Cos(e));
                if(!MatchesDirection(axis,direction))continue;
                var evidence=queries[hand].RadialLimit(Flip(axis));
                if(!evidence.RadialLimit.HasValue)continue;
                float radius=evidence.RadialLimit.Value;
                var center=Flip(region.center.Vector);var target=center+axis*radius*ChallengeFraction;

                float minimum=Mathf.Max(.06f,radius*.18f);
                float exitPull=0;
                for(float pull=MinimumChallengePull;pull<=Mathf.Min(.48f,target.y-EndHeight)+.0001f;pull+=.02f) {
                    if(!PullSupported(hand,target,pull))break;exitPull=pull;
                }
                if(target.z<.12f||target.y<EndHeight+.13f||Mathf.Abs(target.x)>.65f||exitPull<MinimumChallengePull||!PullSupported(hand,target,exitPull))continue;
                int accepted=0;
                foreach(var preparation in preparations) {
                    var start=preparation-Vector3.up*.12f;var delta=target-start;
                    if(!MatchesDirection(delta,direction)||delta.y<.18f||delta.magnitude-ContactAllowance<minimum)continue;
                    var startEvidence=queries[hand].Query(Flip(start),Input.frame.id);
                    if(!startEvidence.RadialLimit.HasValue||startEvidence.RadiusFromCenter.Value>startEvidence.RadialLimit.Value*.72f)continue;
                    bool supported=true;int samples=Mathf.CeilToInt(delta.magnitude/.02f);
                    for(int k=0;k<=samples&&supported;k++)supported=queries[hand].Query(Flip(Vector3.Lerp(start,target,k/(float)samples)),Input.frame.id).State=="assumedReachable";
                    if(!supported)continue;
                    result.Add(new TargetOption{Target=target,Preparation=preparation,MinimumExtra=minimum,ExitPull=exitPull});
                    if(++accepted>=5)break;
                }
            }
            return result;
        }
        List<Vector3> Candidates(int hand,float fraction,float pull,float minimumDepth=.18f) {
            var r=Input.GetArm(hand==0?"left":"right").assumedRegion;
            var result=new List<Vector3>();
            var directions=new List<Vector3>();
            foreach(var face in r.triangles) {var d=Vector3.zero;foreach(int i in face.indices)d+=(r.nodes[i].position.Vector-r.center.Vector).normalized;directions.Add(d.normalized);}
            for(int elevation=0;elevation<=80;elevation+=10)for(int yaw=-60;yaw<=60;yaw+=15) {
                float e=elevation*Mathf.Deg2Rad,y=yaw*Mathf.Deg2Rad;
                directions.Add(Flip(new Vector3(Mathf.Sin(y)*Mathf.Cos(e),Mathf.Sin(e),Mathf.Cos(y)*Mathf.Cos(e))));
            }
            foreach(var direction in directions) {
                var limit=queries[hand].RadialLimit(direction);
                if(!limit.RadialLimit.HasValue)continue;
                var p=Flip(r.center.Vector+direction.normalized*limit.RadialLimit.Value*fraction);
                if(p.z<minimumDepth||p.y<EndHeight+.13f||Mathf.Abs(p.x)>.65f||!PullSupported(hand,p,pull))continue;
                result.Add(p);
            }
            return result;
        }
        bool PathSupported(int hand,Vector3 from,Vector3 to) {
            int samples=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(from,to)/.02f));
            for(int i=0;i<=samples;i++)if(queries[hand].Query(Flip(Vector3.Lerp(from,to,i/(float)samples)),Input.frame.id).State!="assumedReachable")return false;
            return true;
        }
        bool PullSupported(int hand,Vector3 p,float distance) {
            if(distance<0)return false;
            int count=Mathf.CeilToInt(distance/.02f);
            for(int i=0;i<=count;i++) {
                var q=Flip(p-Vector3.up*distance*i/Mathf.Max(1,count));
                if(queries[hand].Query(q,Input.frame.id).State!="assumedReachable")return false;
            }
            return true;
        }
        int Add(List<Vector3> candidates,int hand,float height) {
            int start=random.Next(candidates.Count);
            for(int n=0;n<candidates.Count;n++) {
                var local=candidates[(start+n)%candidates.Count];var position=local+Vector3.up*height;
                // Separate front-projected mounting footprints as well as 3D contacts.
                // Different depths alone must not permit two holds to share the same rock face.
                if(positions.Any(p=>Vector3.Distance(p,position)<.125f ||
                    (Mathf.Abs(p.x-position.x)<.14f && Mathf.Abs(p.y-position.y)<.11f)))continue;
                positions.Add(position);LocalTargets.Add(local);ArrivalHeights.Add(height);RecommendedHands.Add(hand);Evidence.Add("assumedReachable");return Count-1;
            }
            throw new InvalidOperationException("홀드가 겹쳐 코스를 연결하지 못했습니다. 측정과 기준 높이를 재확인해 주세요.");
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
                    var point=scenery.InverseTransformPoint(contact.transform.TransformPoint(corner))-Vector3.up*pair.Cap;
                    nearest=Mathf.Min(nearest,Vector3.Dot(point-pair.PreparationEnd,axis));
                }
                pair.SurfaceExtra=nearest-.025f;
                if(pair.SurfaceExtra+.001f<pair.MinimumExtra)throw new InvalidOperationException("도전 홀드의 실제 잡기 표면이 너무 가깝습니다. 코스를 재확인해 주세요.");
            }
        }
    }
}
#endif
