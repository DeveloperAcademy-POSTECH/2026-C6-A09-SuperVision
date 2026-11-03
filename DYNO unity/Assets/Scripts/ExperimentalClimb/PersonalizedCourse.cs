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
    public sealed class ChallengePair {
        public int A, B, RecommendedHand;
        public float Cap;
        public bool Completed;
    }
    public sealed class ChallengeGate {
        public readonly ChallengePair[] Pairs;
        public ChallengeGate(ChallengePair[] pairs) { Pairs=pairs; }
        public float Limit => Pairs.Where(p=>!p.Completed).Select(p=>p.Cap).DefaultIfEmpty(float.PositiveInfinity).Min();
        public bool Complete => Pairs.All(p=>p.Completed);
        public event Action<int,int> Acquired;
        public void Acquire(int hold,int hand=-1) { foreach(var p in Pairs) if(p.B==hold&&!p.Completed){p.Completed=true;Acquired?.Invoke(hold,hand);} }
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
        static Vector3 Flip(Vector3 p)=>new Vector3(p.x,p.y,-p.z);
        public PersonalizedCourse(Result input,int seed,float endHeight) {
            if(input?.schemaVersion==2)
                throw new InvalidOperationException("이번 측정은 환측 한쪽 자료입니다. A/B 실험은 양손 자료가 필요하므로 타이틀에서 더미 데이터로 테스트해 주세요.");
            if(input==null||input.workflowStatus!="completed"||input.frame==null||
                input.arms.Any(a=>a.workflowStatus!="completed"||a.assumedRegion?.status!="partialCandidate"))
                throw new InvalidOperationException("양손 측정 자료가 부족합니다. 측정을 짧게 재확인해 주세요.");
            if(float.IsNaN(endHeight)||endHeight>-.15f||endHeight<-.65f)throw new ArgumentException("명치 기준 높이를 다시 맞춰 주세요.");
            Input=input;Seed=seed;EndHeight=endHeight;random=new System.Random(seed);
            var easy=new List<Vector3>[2];var hard=new List<Vector3>[2];
            for(int h=0;h<2;h++) {
                easy[h]=Candidates(h,.65f,.12f);hard[h]=Candidates(h,.92f,.12f);
                if(easy[h].Count==0||hard[h].Count==0)throw new InvalidOperationException("연결 가능한 홀드가 부족합니다. 양손 측정과 명치 높이를 재확인해 주세요.");
            }
            float height=0;var pairs=new List<ChallengePair>();
            // Two challenge sets, one recommended B per hand, separated by four ordinary pulls.
            for(int set=0;set<2;set++) {
                for(int row=0;row<4;row++) { int h=row%2;Add(easy[h],h,height);height+=.12f; }
                int bHand=set, aHand=1-bHand;
                // A must have support along its full vertical pull to the chosen endpoint.
                var aOptions=easy[aHand].Where(p=>PullSupported(aHand,p,p.y-EndHeight)).ToList();
                if(aOptions.Count==0)throw new InvalidOperationException("A를 기준선까지 당길 후보가 없습니다. 기준 높이와 측정을 재확인해 주세요.");
                int a=Add(aOptions,aHand,height);
                float cap=height+LocalTargets[a].y-EndHeight;
                int b=Add(hard[bHand],bHand,cap);
                pairs.Add(new ChallengePair {A=a,B=b,Cap=cap,RecommendedHand=bHand});
                height=cap+.12f;
            }
            for(int row=0;row<4;row++){Add(easy[row%2],row%2,height);height+=.12f;}
            Pairs=pairs.ToArray();GoalHeight=height;
            // Generation order is climbing order; facet extents enclose neighbours even across lower B targets.
            var order=Enumerable.Range(0,Count).OrderBy(i=>positions[i].y).ToArray();
            var oldPositions=positions.ToArray();var oldHands=RecommendedHands.ToArray();var oldTargets=LocalTargets.ToArray();var oldHeights=ArrivalHeights.ToArray();
            var remap=new int[Count];
            for(int i=0;i<Count;i++){int old=order[i];remap[old]=i;positions[i]=oldPositions[old];RecommendedHands[i]=oldHands[old];LocalTargets[i]=oldTargets[old];ArrivalHeights[i]=oldHeights[old];}
            foreach(var p in Pairs){p.A=remap[p.A];p.B=remap[p.B];}
            var bounds=new Bounds(positions[0],Vector3.zero);
            for(int i=0;i<Count;i++){bounds.Encapsulate(positions[i]);Facets.Add(new CliffFacet(i,1,positions[i]+Vector3.forward*.08f,Vector2.zero,positions[i].y-.06f,positions[i].y+.06f));}
            Bounds=bounds;
        }
        List<Vector3> Candidates(int hand,float fraction,float pull) {
            var r=Input.GetArm(hand==0?"left":"right").assumedRegion;
            var result=new List<Vector3>();
            foreach(var face in r.triangles) {
                var direction=Vector3.zero;foreach(int i in face.indices)direction+=(r.nodes[i].position.Vector-r.center.Vector).normalized;
                var limit=AssumedReachRegionReader.RadialLimit(r,direction);
                if(!limit.RadialLimit.HasValue)continue;
                var p=Flip(r.center.Vector+direction.normalized*limit.RadialLimit.Value*fraction);
                if(p.z<.18f||p.y<EndHeight+.13f||Mathf.Abs(p.x)>.65f||!PullSupported(hand,p,pull))continue;
                result.Add(p);
            }
            return result;
        }
        bool PullSupported(int hand,Vector3 p,float distance) {
            if(distance<0)return false;
            var r=Input.GetArm(hand==0?"left":"right").assumedRegion;
            int count=Mathf.CeilToInt(distance/.02f);
            for(int i=0;i<=count;i++) {
                var q=Flip(p-Vector3.up*distance*i/Mathf.Max(1,count));
                if(AssumedReachRegionReader.Query(r,q,Input.frame.id).State!="assumedReachable")return false;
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
        }
    }
}
#endif
