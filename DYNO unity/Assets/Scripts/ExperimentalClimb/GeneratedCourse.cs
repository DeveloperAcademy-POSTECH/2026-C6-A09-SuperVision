#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using SuperVision.ReachData;
namespace SuperVision.ExperimentalClimb {
    // Code-only development controls. Ordinary builds use a long random course without markers.
    public static class GeneratedCourseDevelopment {
        public static bool UseShortCourse = false;
        public static bool ShowHoldMarkers = false;
        public static int? FixedSeed = null;
        static readonly int[] seeds = { 1, 7, 42, 73, 97 };
        static readonly System.Random random = new System.Random();
        public static int NextSeed() => FixedSeed ?? seeds[random.Next(seeds.Length)];
    }
    [Serializable] public sealed class GeneratedCourseSettings {
        // Course length only. These are engineering defaults, independent of reach fractions/timer.
        public float lowerGoal=5.292f, upperGoal=10.584f;
        public bool upper = true;
        public float Goal=>upper?upperGoal:lowerGoal;
        public int Sections=>upper?6:3;
        public void Validate(){if(float.IsNaN(Goal)||float.IsInfinity(Goal)||Goal<3||Goal>20)throw new ArgumentException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("코스 길이 설정을 확인해 주세요.", "Check the course length."));}
    }
    public sealed partial class PersonalizedCourse {
        public bool Generated {get;private set;}
        public float MaximumAuditedGain=1;public int AuditedAmplifiedSteps,MappingCorrections;
        [Serializable] public sealed class MappingStep {public int hold;public float body;public int hand;public Vector3 target;public float pull;public Vector3[] targets;}
        [Serializable] public sealed class MappingRequest {public string frameID;public MappingStep[] steps;}
        public MappingRequest BuildMappingRequest(List<CourseStep> route) {
            float height=0;int required=0;var steps=new List<MappingStep>();
            foreach(var step in route) {
                int i=step.Hold;
                steps.Add(new MappingStep{hold=i,body=height,hand=step.Hand,target=Flip(positions[i]-Vector3.up*height),pull=step.DepartureHeight-height,
                    targets=Enumerable.Range(0,Count).Where(n=>RequiredChallenges[n]<=required).Select(n=>Flip(positions[n]-Vector3.up*height)).ToArray()});
                if(required<Pairs.Length&&Pairs[required].B==i)required++;
                height=step.DepartureHeight;
            }
            return new MappingRequest{frameID=Input.frame.id,steps=steps.ToArray()};
        }
        public const float SupportStep=.005f, BoundaryReserve=.015f;
        public readonly List<string> Roles=new List<string>();
        // The Python generator's three A→B unit directions. Never replace with center-origin radii.
        public static readonly Vector3[] AuthoredDirections={new Vector3(.49f,.59f,-.23f).normalized,new Vector3(-.46f,.49f,.18f).normalized,new Vector3(-.06f,.73f,-.15f).normalized};
        public static float SupportedRayLength(Vector3 start, Vector3 direction, Func<Vector3,bool> supports)
        {
            if (!supports(start)) return 0;
            float distance = 0;
            for (float d = SupportStep; d <= 1.05f; d += SupportStep)
            {
                if (!supports(start + direction * d)) break;
                distance = d;
            }
            return distance;
        }
        sealed class Window {public float Low,High,End;}
        sealed class RouteNode {public int Hold,Hand,Required;public float Low,High,Y;public RouteNode Parent;}
        readonly List<Window[]> generatedWindows=new List<Window[]>();
        public PersonalizedCourse(Result input,int seed,GeneratedCourseSettings settings, System.Threading.CancellationToken cancellation = default) {
            settings.Validate();
            if(input?.schemaVersion==2)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("현재 새 측정은 환측 한쪽만 기록합니다. 양손 코스에는 기존 양손 자료 또는 명시적으로 선택한 더미가 필요합니다.", "New measurements record one side. Choose saved two-hand data or the test profile."));
            if(input==null||input.frame==null||input.workflowStatus!="completed"||input.arms==null||input.arms.Length!=2||
               input.GetArm("left")==null||input.GetArm("right")==null||input.arms.Any(a=>a.workflowStatus!="completed"||a.assumedRegion?.status!="partialCandidate"||a.assumedRegion.frameID!=input.frame.id))
                throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("양손의 지원되는 측정 자료가 부족합니다. 더미로 자동 대체하지 않습니다. 측정을 재확인해 주세요.", "There isn’t enough data for both hands. Check the measurement."));
            ReachWorkspaceReader.ValidateFrame(input.frame);
            Input=input;Seed=seed;EndHeight=-.4f;Generated=true;random=new System.Random(seed);
            for(int h=0;h<2;h++)queries[h]=new AssumedReachRegionReader.PreparedQueries(input.GetArm(h==0?"left":"right").assumedRegion);
            var pairs=new List<ChallengePair>();
            float blockLength=settings.Goal/settings.Sections;
            var order=Enumerable.Range(0,3).OrderBy(_=>random.Next()).ToArray();
            for(int block=0;block<settings.Sections;block++) {
                int before=Count;bool connected=false;Exception failure=null;
                for(int attempt=0;attempt<90&&!connected;attempt++) {
                    cancellation.ThrowIfCancellationRequested();
                    TrimGenerated(before);
                    if(pairs.Count>block)pairs.RemoveRange(block,pairs.Count-block);
                    try {
                        float baseHeight=block*blockLength;
                        float z=.43f+Between(-.025f,.025f),lastX=.14f;
                        for(int row=0;row<4;row++) {
                            z=Mathf.Clamp(z+Between(-.045f,.045f),.29f,.57f);
                            float x=row==2?Between(-.08f,.08f):(lastX>0?Between(-.28f,-.13f):Between(.13f,.28f));lastX=x;
                            float body=baseHeight+blockLength*(.10f+.13f*row);
                            int main=AddGenerated(new Vector3(x,body+EndHeight,z),"normal",block);
                            // A nearby central alternative, not an extra mandatory step.
                            if(row==0||row==2) {
                                int option=AddGenerated(new Vector3(row==2?(x>0?-.24f:.24f):Between(-.065f,.065f),body+EndHeight+.075f,z+Between(-.025f,.025f)),"option",block);
                                ChoiceRows.Add(new[]{main,option});
                            }
                        }
                        int template=order[block%3];var direction=AuthoredDirections[template];
                        float ax=new[]{-.24f,.18f,.12f}[template]+Between(-.018f,.018f);
                        float az=new[]{.55f,.36f,.49f}[template]+Between(-.012f,.012f);
                        float ay=baseHeight+blockLength*.56f+EndHeight;
                        int a=AddGenerated(new Vector3(ax,ay,az),"A",block);
                        // A is fixed now. Test the actual post-pull hand location in the registered frame.
                        // Search a ray FROM THIS POINT, checking every intervening support sample.
                        float best=0,bestRay=0;int bHand=-1;Vector3 target=default;
                        float reference=PullLimitFor(a);
                        var start=positions[a]-Vector3.up*reference;
                        for(int h=0;h<2;h++) {
                            float distance = SupportedRayLength(start, direction, point => GeneratedSupported(h, point));
                            // Engineering use of the supported ray, not a clinical maximum.
                            float length=Mathf.Min(Mathf.Max(0,distance*.92f-BoundaryReserve),(blockLength*.44f-.16f)/direction.y);
                            var b=positions[a]+direction*length;
                            if(length<.24f||b.y>baseHeight+blockLength-.55f)continue;
                            var w=WindowAt(h,b);
                            if(w==null||reference<w.Low-.001f||reference>w.High+.001f||w.High-reference<.09f)continue;
                            if(length>best){best=length;bestRay=distance;bHand=h;target=b;}
                        }
                        if(bHand<0)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("A 고정점에서 해당 방향의 지원 경로가 부족합니다.", "Not enough reach data for this direction from hold A."));
                        int bId=AddGenerated(target,"B",block,bHand);
                        var pair=new ChallengePair{A=a,B=bId,Preparation=a,RecommendedHand=bHand,ReferenceHeight=reference,
                            Direction=ReachDirection.AuthoredVector,PreparationEnd=start,Target=target-Vector3.up*reference,MinimumExtra=.06f,
                            PlannedExtra=best-ContactAllowance,UnitDirection=direction,SupportedRayLength=bestRay};
                        float recoveryStart=PullLimitFor(bId),remaining=baseHeight+blockLength-recoveryStart;
                        int recoveryCount=remaining>.28f?2:1;
                        var recoveryIds=new List<int>();var starts=new List<Vector3>();var origin=target-Vector3.up*recoveryStart;
                        int recover=-1;
                        for(int row=0;row<recoveryCount;row++) {
                            float expected=recoveryStart+remaining*(row+1)/recoveryCount;
                            var point=new Vector3(Mathf.Lerp(target.x,bHand==0?-.14f:.14f,(row+1f)/recoveryCount*.5f),expected+EndHeight,Mathf.Lerp(target.z,.43f,(row+1f)/recoveryCount*.5f));
                            var window=WindowAt(bHand,point);if(window==null)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("회복 지원 열 없음", "No supported recovery row was found."));
                            point.y=expected+window.End;
                            var local=point-Vector3.up*(row==0?recoveryStart:PullLimitFor(recover));
                            if(Vector3.Distance(origin,local)>.40f||!PathSupported(bHand,origin,local))throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("B 이후 회복 연결 경로 부족", "No supported recovery path from hold B."));
                            starts.Add(origin);recover=AddGenerated(point,"recovery",block+1,bHand);recoveryIds.Add(recover);
                            origin=point-Vector3.up*PullLimitFor(recover);
                        }
                        pair.Recovery=recoveryIds.ToArray();pair.RecoveryStarts=starts.ToArray();
                        pairs.Add(pair);
                        // Validate the entire partial course, all B checkpoints, both supported hands.
                        if(!SolveGenerated(pairs,recover,null,out var route))throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("일반 구간 / 필수 B / 회복 연결 없음", "No route through the required holds was found."));
                        connected=true;
                    }catch(InvalidOperationException e){failure=e;}
                }
                if(!connected)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("이 자료로 코스를 연결하지 못했습니다. 구간 ", "This data couldn’t connect the course. Section ")+(block+1)+" · "+failure?.Message);
            }
            Pairs=pairs.ToArray();
            int final=Count-1;
            // Keep exact configured ordinary goal, correcting only final ordinary contact height.
            positions[final]+=Vector3.up*(settings.Goal-PullLimitFor(final));
            generatedWindows[final]=new[]{WindowAt(0,positions[final]),WindowAt(1,positions[final])};
            GoalHeight=settings.Goal;
            if(!SolveGenerated(pairs,final,null,out var primary))throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("마지막 일반 홀드까지 연결할 수 없습니다.", "The final hold couldn’t be connected."));
            PrimaryRoute.AddRange(primary);
            List<CourseStep> alternate=null;
            foreach(var step in primary.Where(s=>Roles[s.Hold]=="normal"||Roles[s.Hold]=="option"))
                if(SolveGenerated(pairs,final,step.Hold,out var found)){alternate=found;break;}
            AlternateRoute.AddRange(alternate??primary.Select(s=>new CourseStep(s.Hold,s.DepartureHeight){Hand=s.Hand}));
            foreach(var step in PrimaryRoute) {
                int i=step.Hold;float arrival=PrimaryRoute.IndexOf(step)==0?0:PrimaryRoute[PrimaryRoute.IndexOf(step)-1].DepartureHeight;
                ArrivalHeights[i]=arrival;LocalTargets[i]=positions[i]-Vector3.up*arrival;
            }
            FinalizeGenerated();
        }
        float Between(float low,float high)=>low+(float)random.NextDouble()*(high-low);
        bool GeneratedSupported(int hand,Vector3 local)=>queries[hand].Query(Flip(local),Input.frame.id).State=="assumedReachable";
        Window WindowAt(int hand,Vector3 position) {
            // Scan supported vertical runs. Never join separated runs or fill unknowns.
            float low=0,high=0;bool inside=false;Window longest=null;
            for(int n=0;n<=200;n++) {
                float y=EndHeight+n*SupportStep;
                bool supported=GeneratedSupported(hand,new Vector3(position.x,y,position.z));
                if(supported&&!inside){low=y;inside=true;}
                if(supported)high=y;
                if(inside&&(!supported||n==200)) {
                    float bottom=low<=EndHeight+.00001f?EndHeight:low+BoundaryReserve;
                    float top=high-BoundaryReserve;
                    if(top-bottom>=.075f&&(longest==null||top-bottom>longest.High-longest.Low))
                        longest=new Window{Low=position.y-top,High=position.y-bottom,End=bottom};
                    inside=false;
                }
            }
            return longest;
        }
        int AddGenerated(Vector3 position,string role,int required,int preferred=-1) {
            if(positions.Any(p=>Vector3.Distance(p,position)<.125f||(Mathf.Abs(p.x-position.x)<.13f&&Mathf.Abs(p.y-position.y)<.10f)))
                throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("장착 면 겹침 ", "Overlapping mounting surfaces: ")+role+" "+position);
            var w=new[]{WindowAt(0,position),WindowAt(1,position)};
            int hand=preferred>=0?preferred:w[0]!=null&&(w[1]==null||w[0].High>w[1].High)?0:1;
            if(w[hand]==null)throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("지원되는 홀드 열 없음", "No supported row of holds was found."));
            int id=Count;positions.Add(position);Roles.Add(role);generatedWindows.Add(w);
            LocalEndHeights.Add(w[hand].End);RequiredChallenges.Add(required);RecommendedHands.Add(hand);
            ArrivalHeights.Add(Mathf.Max(0,w[hand].Low));LocalTargets.Add(position-Vector3.up*Mathf.Max(0,w[hand].Low));Evidence.Add("registeredSupportedPath");return id;
        }
        void TrimGenerated(int count) {
            if(Count==count)return;
            Roles.RemoveRange(count,Count-count);generatedWindows.RemoveRange(count,Count-count);
            ChoiceRows.RemoveAll(row=>row.Any(i=>i>=count));Truncate(count);
        }
        bool SolveGenerated(List<ChallengePair> pairs,int final,int? forbidden,out List<CourseStep> route) {
            var nodes=new List<RouteNode>();
            foreach(int i in Enumerable.Range(0,Count).OrderBy(i=>positions[i].y)) {
                if(i==forbidden)continue;
                var incoming=nodes.ToArray();
                for(int h=0;h<2;h++) {
                    var w=generatedWindows[i][h];if(w==null)continue;
                    foreach(var prev in new RouteNode[]{null}.Concat(incoming)) {
                        int required=prev?.Required??0;
                        if(RequiredChallenges[i]>required||(prev!=null&&positions[i].y<=prev.Y+.02f))continue;
                        int b=pairs.FindIndex(p=>p.B==i);if(b>=0&&b!=required)continue;
                        float arrival=Mathf.Max(prev?.Low??0,w.Low),available=prev?.High??0;
                        if(arrival>available+.00001f||arrival>w.High-.005f)continue;
                        int next=required+(b>=0?1:0);
                        // Never grant a hand more stroke than the fixed, shared hold endpoint.
                        float cap=Mathf.Min(w.High,PullLimitFor(i));
                        if(cap<arrival+.005f)continue;
                        var existing=nodes.FirstOrDefault(n=>n.Hold==i&&n.Hand==h&&n.Required==next);
                        if(existing!=null&&existing.Low<=arrival)continue;
                        if(existing!=null)nodes.Remove(existing);
                        nodes.Add(new RouteNode{Hold=i,Hand=h,Required=next,Low=arrival,High=cap,Y=positions[i].y,Parent=prev});
                    }
                }
            }
            var end=nodes.Where(n=>n.Hold==final&&n.Required==pairs.Count).OrderByDescending(n=>n.High).FirstOrDefault();
            route=new List<CourseStep>();if(end==null)return false;
            float departure=end.High;
            for(var node=end;node!=null;node=node.Parent) {
                RecommendedHands[node.Hold]=node.Hand;
                route.Add(new CourseStep(node.Hold,departure){Hand=node.Hand});departure=node.Low;
            }
            route.Reverse();return true;
        }
        public bool ApplyMappingLimit(int hold,float cap) {
            if(hold<0||hold>=Count||float.IsNaN(cap)||float.IsInfinity(cap)||cap>=PullLimitFor(hold)-.001f)return false;
            runtimePullCaps[hold]=Mathf.Max(0,cap);
            var pairs=Pairs.ToList();
            if(!SolveGenerated(pairs,Count-1,null,out var primary)||Mathf.Abs(primary[primary.Count-1].DepartureHeight-GoalHeight)>.00001f)return false;
            List<CourseStep> alternate=null;
            foreach(var step in primary.Where(s=>Roles[s.Hold]=="normal"||Roles[s.Hold]=="option"))
                if(SolveGenerated(pairs,Count-1,step.Hold,out var found)){alternate=found;break;}
            PrimaryRoute.Clear();PrimaryRoute.AddRange(primary);
            AlternateRoute.Clear();AlternateRoute.AddRange(alternate??primary.Select(s=>new CourseStep(s.Hold,s.DepartureHeight){Hand=s.Hand}));
            return true;
        }
        public bool RuntimeSupportLimited {get;private set;}
        public event Action<int,int,float,float,Vector3> RealPalmCapped;
        readonly int[] checkedHold={-1,-1};readonly Vector3[] checkedAnchor=new Vector3[2];
        public bool MeasuredPalmSupported(int hand,Vector3 palm)=>GeneratedSupported(hand,palm);
        // Actual wrist–middle-proximal midpoint, in the fixed registered game frame.
        // Never substitute an amplified finger contact for the measured real palm.
        public void ConstrainRealPull(int hold,int hand,float bodyHeight,Vector3 realPalm) {
            if(!Generated||hold<0)return;
            var anchor=realPalm+Vector3.up*bodyHeight;
            if(checkedHold[hand]==hold&&(checkedAnchor[hand]-anchor).sqrMagnitude<.00000001f)return;
            checkedHold[hand]=hold;checkedAnchor[hand]=anchor;
            float fixedCap=PullLimitFor(hold),supported=bodyHeight;
            var real=realPalm;
            if(GeneratedSupported(hand,real)) {
                int samples=Mathf.CeilToInt(Mathf.Max(0,fixedCap-bodyHeight)/SupportStep);
                for(int n=1;n<=samples;n++) {
                    float next=Mathf.Min(fixedCap,bodyHeight+n*SupportStep);
                    if(!GeneratedSupported(hand,realPalm-Vector3.up*(next-bodyHeight)))break;
                    supported=next;
                }
            }
            if(supported<fixedCap-.001f) {
                RuntimeSupportLimited=true;
                runtimePullCaps[hold]=Mathf.Min(fixedCap,Mathf.Max(bodyHeight,supported-BoundaryReserve));
                RealPalmCapped?.Invoke(hold,hand,bodyHeight,runtimePullCaps[hold],realPalm);
                PersonalizedExperiment.Status(SuperVision.CourseStart.DynoInterfaceLanguage.Text("실제 손의 측정 지원 경계에서 당김을 멈췄습니다. 연결이 닿지 않으면 측정을 재확인해 주세요.", "Pulling stopped at your measured reach limit. If the next hold is out of reach, check your measurement."));
            }
        }
        void FinalizeGenerated() {
            var order=Enumerable.Range(0,Count).OrderBy(i=>positions[i].y).ToArray();var remap=new int[Count];
            for(int i=0;i<Count;i++)remap[order[i]]=i;
            Reorder(positions,order);Reorder(RecommendedHands,order);Reorder(LocalTargets,order);Reorder(ArrivalHeights,order);
            Reorder(LocalEndHeights,order);Reorder(RequiredChallenges,order);Reorder(Evidence,order);Reorder(Roles,order);Reorder(generatedWindows,order);
            foreach(var s in PrimaryRoute.Concat(AlternateRoute))s.Hold=remap[s.Hold];
            for(int r=0;r<ChoiceRows.Count;r++)ChoiceRows[r]=ChoiceRows[r].Select(i=>remap[i]).ToArray();
            foreach(var p in Pairs){p.A=remap[p.A];p.B=remap[p.B];p.Preparation=remap[p.Preparation];p.Recovery=p.Recovery.Select(i=>remap[i]).ToArray();}
            var bounds=new Bounds(positions[0],Vector3.zero);
            for(int i=0;i<Count;i++){bounds.Encapsulate(positions[i]);Facets.Add(new CliffFacet(i,1,positions[i]+Vector3.forward*.08f,Vector2.zero,positions[i].y-.06f,positions[i].y+.06f));}
            Bounds=bounds;
        }
        static void Reorder<T>(List<T> values,int[] order){var old=values.ToArray();for(int i=0;i<order.Length;i++)values[i]=old[order[i]];}
    }
    public static class GeneratedMappingValidation {
        // 1 accepted, 2 supported-pull correction, 0 unsupported/invalid. Positions and A→B
        // vectors stay fixed; solve a new optional path through the same B checkpoints.
        public static int Validate(PersonalizedCourse plan,Func<PersonalizedCourse.MappingRequest,float[],int> evaluate) {
            var correction=new float[5];
            for(int attempt=0;attempt<24;attempt++) {
                bool adjusted=false;
                foreach(var route in new[]{plan.PrimaryRoute,plan.AlternateRoute}) {
                    int status=evaluate(plan.BuildMappingRequest(route),correction);
                    plan.MaximumAuditedGain=Mathf.Max(plan.MaximumAuditedGain,correction[2]);plan.AuditedAmplifiedSteps=Mathf.Max(plan.AuditedAmplifiedSteps,(int)correction[3]);
                    if(status==1)continue;
                    if(status!=2||!plan.ApplyMappingLimit((int)correction[0],correction[1]))
                        throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("실제/증폭 손의 지원 경로를 연결할 수 없습니다. 코스 시작을 보류하고 측정을 재확인해 주세요.", "The tracked and amplified hand paths couldn’t be connected. Check your measurement."));
                    adjusted=true;break;
                }
                if(!adjusted){plan.MappingCorrections=attempt;return attempt;}
            }
            throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("지원 경계 조정 후 코스가 연결되지 않습니다. 측정을 재확인해 주세요.", "The course couldn’t be connected after adjusting the reach limit. Check your measurement."));
        }
    }
}
#endif
