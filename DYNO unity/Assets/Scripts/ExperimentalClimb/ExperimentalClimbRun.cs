#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using UnityEngine;
using SuperVision.Climbing;
namespace SuperVision.ExperimentalClimb
{
    // Adapts the teammate-owned prefab/surface/feedback APIs without a scene-authored course.
    public sealed class ExperimentalClimbRun : MonoBehaviour,IClimbContacts
    {
        public const float HoldVisualSize=.12f;
        public const float NewBasicHoldSize=.16f, CrossHoldSize=.36f;
        public const float CrossContactPadding=.008f, CrossGripSlack=.035f;
        public float ContactPaddingFor(int hold) => Holds[hold].IsCrossHold ? CrossContactPadding : gripSettings.contactPadding;
        public float GripSlackFor(int hold) => Holds[hold].IsCrossHold ? CrossGripSlack : gripSettings.maximumGripSlack;
        public float MountOverlapFor(int hold) => Holds[hold].UsesAuthoredVariant ? Mathf.Min(mountOverlap,.002f) : mountOverlap;
        [Tooltip("HMD-to-estimated-shoulder offset in metres. Used only by jump input, never by hold placement; not an anatomical measurement.")]
        [Range(0f, .5f)] public float estimatedShoulderDrop = SummitTopOut.DefaultEstimatedShoulderDrop;
        public const float AdditionalHoldPullDistance=.30f;
        public IClimbLayout Layout {get;private set;}
        public int AffectedHand {get;set;}=-1;
        public bool VisualsFitted {get;private set;}
        public readonly List<ClimbingHold> Holds=new List<ClimbingHold>();
        readonly List<HoldFeedbackController> feedback=new List<HoldFeedbackController>();
        readonly List<OrientedHoldContact> contacts=new List<OrientedHoldContact>();
        float mountOverlap;
        public SummitTopOut Tutorial {get;private set;}
        public bool InTutorial => Rope == null && Tutorial!=null && !Tutorial.Completed && Motor.Height < (summitBackdrop?.JumpHoldHeight ?? FloatingDemoCourse.JumpDeck) + .35f;
        bool launcherEngaged;

        ClimbPrototypeSettings gripSettings;
        ClimbBackdropView summitBackdrop;
        GameObject summitDecoration;
        public SummitTopOut Summit {get;private set;}
        SummitTopOut approachingSummit;
        public SummitTopOut AvailableSummit => Summit ?? approachingSummit;
        public float MinimumSummitHeight {get;private set;}
        public const float SummitHoldClearance=.30f;
        public bool HasGrabbed {get;private set;}
        public Transform MovingRoot => movingRoot;
        public ClimbBackdropView Wall => summitBackdrop;
        public DemoRopeTraverse CurrentTraverse => Rope?.MainRun?.CurrentTraverse ?? Rope;
        // Keep the forest through the first rope and lower map.
        public DemoRopeTraverse SkyTransitionRope => Rope?.MainRun?.Rope;
        public float StageProgress => Rope==null ? Mathf.Clamp01(FirstStageProgress) :
            ((Rope.StoneRun?.Motor.Height ?? 0)+Rope.Progress*Rope.Length+Rope.MainRun.StageProgress*Rope.MainRun.Layout.GoalHeight) /
            ((Rope.StoneRun?.Layout.GoalHeight ?? 0)+Rope.Length+Rope.MainRun.Layout.GoalHeight);
        public bool IsCompleted => completionSent;
        public float summitHeadToChest=.30f, summitTravelSeconds=2.5f, summitEyeClearance=1.15f;
        public bool HasSummit => summitBackdrop != null;
        DemoRopeTraverse preparedRope;
        public ExperimentalClimbRun PrepareRopeTraverse()
        {
            if (!(Layout is FloatingDemoCourse route) || Tutorial!=null || preparedRope!=null) return null;
            if(!route.FinalIsland)
            {
                preparedRope=gameObject.AddComponent<DemoRopeTraverse>();
                preparedRope.Prepare(movingRoot,summitBackdrop,holdPrefab);
            }
            if(!route.MainCourse && summitBackdrop.TutorialHold!=null) gameObject.AddComponent<TutorialHoldHints>();
            var hold=summitBackdrop.TutorialHold;
            if(hold!=null)
            {
                var left=transform.InverseTransformPoint(hold.FrontPoint(0));
                var right=transform.InverseTransformPoint(hold.FrontPoint(1));
                Tutorial=new SummitTopOut(left,right,Vector3.zero,gripSettings,new PrototypeGripProvider(gripSettings),-.20f,summitTravelSeconds*.5f);
                Tutorial.LaunchPastHolds=true;
                Tutorial.JumpEnabled=true;
                BindLongHold(Tutorial,hold);
            }
            return preparedRope?.MainRun;
        }
        void BindLongHold(SummitTopOut action,WideHoldSurface hold)
        {
            var sound=hold.GetComponent<BilateralHoldAudio>()??hold.gameObject.AddComponent<BilateralHoldAudio>();
            sound.StandardFeedback=feedback[0];
            action.JumpLaunched+=sound.PlayLaunch;
            action.SurfaceDistance=point=>hold.Distance(transform.TransformPoint(point));
            var touch=hold.gameObject.AddComponent<LongHoldTouch>();
            touch.Initialize(hold,feedback[0],movingRoot);
            action.ContactBegan+=(hand,point)=>touch.Show(hand,transform.TransformPoint(point));
        }
        public DemoRopeTraverse Rope { get; private set; }
        public float ProgressFraction => Layout is FloatingDemoCourse
            ? (completionSent ? 1 : Rope == null ? .14f * FirstStageProgress : .14f + .04f * Rope.Progress + .82f * (Rope.MainRun.Rope==null ? Rope.MainRun.StageProgress*.41f : .41f+.59f*Rope.MainRun.StageProgress))
            : FirstStageProgress;
        float FirstStageProgress => !HasSummit ? Motor.Height/Layout.GoalHeight : completionSent ? 1 : Summit == null ? .9f*Mathf.Clamp01(Motor.Height/Layout.GoalHeight) : Mathf.Min(.999f,.9f+.04f*Summit.Pull/Summit.PullDistance+.06f*Summit.Travel/Summit.TravelSeconds);
        public void EnableSummit(ClimbBackdropView backdrop)
        {
            summitBackdrop = backdrop;
            if (Motor == null) return;
            Motor.KeepContactsAtGoal = true;
            // Only the last island owns the flag and four summit companions. Its
            // moving scenery carries them through ascent, landing and checkpoint resets.
            if(Layout is FloatingDemoCourse finalRoute && finalRoute.FinalIsland && summitDecoration==null)
                summitDecoration=SummitFlagMarker.PlaceOnFinalSummit(movingRoot,backdrop.SummitLanding);
            if (Layout is FloatingDemoCourse route && route.MainCourse && backdrop.SummitHold != null)
            {
                // At the extra ceiling, both bar contacts are at or below the last
                // ordinary hold's height at the original goal.
                float summitGripHeight = Mathf.Max(backdrop.SummitEdgeStart.y, backdrop.SummitEdgeEnd.y);
                Motor.SetSummitApproachRise(Mathf.Max(0, summitGripHeight - route[Motor.FinalHold].position.y));
            }
        }
        readonly HashSet<int> usedHolds=new HashSet<int>();

        GameObject holdPrefab;
        Transform movingRoot;
        // Indexed by PickupPreview.Kind. Null or missing entries place no item.
        public GameObject[] pickupPrefabs;
        readonly List<SuperVision.Pickups.PickupPreview> pickups=new List<SuperVision.Pickups.PickupPreview>();
        public int PickupCount=>pickups.Count;
        const float PickupDiameter=FloatingDemoCourse.PickupDiameter, PickupTouchRadius=.12f;
        ClimbXRInput input;
        public VerticalClimbMotor Motor {get;private set;}
        public bool IsPaused {get;private set;}=true;
        public bool UsedSimulatedInput {get;private set;}
        public event Action Completed;
        // (PickupPreview.Kind, amount) at the moment of touch, before the vanish animation.
        // Later stages forward to the first stage's run, where the controller listens.
        public event Action<int,int> PickupTaken;
        public void RaisePickupTaken(int kind,int amount)=>PickupTaken?.Invoke(kind,amount);
        ClimbHandFrame mockLeft,mockRight;
        ClimbHandFrame latestLeft,latestRight;
        public ClimbHandFrame LatestHand(int hand)=>hand==0?latestLeft:latestRight;
        // Intro touch observes the same fresh hand samples while the climb motor is paused.
        public ClimbHandFrame ReadPresentationHand(int hand) => UsedSimulatedInput
            ? (hand==0 ? mockLeft : mockRight) : input.Read(hand);
        bool completionSent;
        public void PulseFirstHold() => feedback[0].PulseArrival();
        public int Count=>Holds.Count;
        public int UsedHoldCount=>usedHolds.Count;
        public int CourseUsed => UsedHoldCount+(Rope?.StoneRun?.UsedHoldCount ?? 0)+(Rope?.MainRun?.CourseUsed ?? 0);
        public int CourseCount => Count+(preparedRope?.StoneRun?.Count ?? 0)+(preparedRope?.MainRun?.CourseCount ?? 0);
        public float Height(int hold)=>Layout[hold].position.y;
        float holdGrowthProgress = 1f;
        bool hideHoldsWhileFitting;
        float HoldGrowth(int index)
        {
            var bounds = Layout.Bounds;
            float heightOrder = Mathf.InverseLerp(bounds.min.y, bounds.max.y, Layout[index].position.y);
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(heightOrder * .64f, heightOrder * .64f + .36f, holdGrowthProgress));
        }
        public void SetHoldGrowth(float progress)
        {
            if (progress == 1f && holdGrowthProgress == 1f) return;
            holdGrowthProgress = progress;
            if (!VisualsFitted) {
                hideHoldsWhileFitting = true;
                SetHoldRenderersHidden(true);
                return;
            }
            ApplyHoldGrowth();
        }
        void SetHoldRenderersHidden(bool hidden)
        {
            foreach (var hold in Holds)
                foreach (var renderer in hold.GetComponentsInChildren<Renderer>(true))
                    if (!(renderer is ParticleSystemRenderer)) renderer.forceRenderingOff = hidden;
        }
        void ApplyHoldGrowth()
        {
            for (int i = 0; i < feedback.Count; i++) {
                float growth = HoldGrowth(i);
                feedback[i].SetPresentationAlpha(growth);
                feedback[i].SetPresentationGrowth(growth);
            }
        }
        public bool IsHoldAvailable(int hold) => hold >= 0 && hold < Holds.Count && Holds[hold].gameObject.activeSelf &&
            (!hideHoldsWhileFitting || VisualsFitted) &&
            (holdGrowthProgress >= 1f || HoldGrowth(hold) >= 1f);
        bool ropeArrivalOnly;
        public float Distance(int hold,Vector3 contact)=>(!ropeArrivalOnly || hold==0)&&IsHoldAvailable(hold)&&hold<contacts.Count&&contacts.Count==Holds.Count?contacts[hold].Distance(transform.TransformPoint(contact)):float.PositiveInfinity;
        public bool AcceptsHand(int hold,int hand) => IsHoldAvailable(hold) && (!(Layout is FloatingDemoCourse route) ||
            route.HandFor(hold)<0 || route.HandFor(hold)==hand);
        // Warm the ordinary motor while paused, limited to the arrival hold.
        // Its normal freshness/stability/grip rules still apply. Acquisition earns
        // no travel; retain that baseline and ownership when handing off.
        public bool TryRopeArrival(Transform from,ClimbHandFrame left,ClimbHandFrame right,double now)
        {
            if(!IsPaused || !VisualsFitted || !(Layout is FloatingDemoCourse route) || !route.HasRopeArrival)return false;
            ClimbHandFrame Convert(ClimbHandFrame frame)
            {
                frame.wrist=transform.InverseTransformPoint(from.TransformPoint(frame.wrist));
                frame.contact=transform.InverseTransformPoint(from.TransformPoint(frame.contact));
                frame.measurementPalm=transform.InverseTransformPoint(from.TransformPoint(frame.measurementPalm));
                return frame;
            }
            left=Convert(left);right=Convert(right);
            ropeArrivalOnly=true;
            try { Motor.Step(left,right,now); }
            finally { ropeArrivalOnly=false; }
            if(Motor.Grips.Held(0)!=0 && Motor.Grips.Held(1)!=0)return false;
            IsPaused=false;HasGrabbed=true;
            latestLeft=left;latestRight=right;
            RefreshFeedback();
            return true;
        }
        public void Initialize(GameObject prefab,Transform scenery,IClimbLayout layout,float overlap=.008f)
        {
            Layout=layout??throw new ArgumentNullException(nameof(layout));
            holdPrefab=prefab; movingRoot=scenery;mountOverlap=overlap;
            int crossSlot = layout is FloatingDemoCourse floatingLayout ? CrossHoldPlacement.Select(floatingLayout) : -1;
            for(int i=0;i<Layout.Count;i++)
            {
                var placement=Layout[i];
                // Reuse the arrival slot beside/above the rope ring, keeping route indices stable.
                if(i==0 && layout is FloatingDemoCourse arrivalRoute && arrivalRoute.HasRopeArrival)
                    placement.position+=new Vector3(-.16f,.12f,0);
                int hand = layout is FloatingDemoCourse route ? route.HandFor(i) : -1;
                var restriction = hand==0 ? HoldHand.Left : hand==1 ? HoldHand.Right : HoldHand.Either;
                var hold=HoldRuntimeSpawner.Spawn(prefab,movingRoot,placement.position,placement.rotation,Vector3.one,$"Climb_{Layout.Seed}_{i+1:00}",restriction);
                if(hold==null)throw new InvalidOperationException("Team hold spawn failed");
                hold.UseCrossVariant = i == crossSlot;
                Holds.Add(hold);
                var reaction = hold.GetComponent<HoldFeedbackController>();
                reaction.ConfigureDustFrame(movingRoot);
                if (layout is FloatingDemoCourse demo) reaction.SetCourseAccent(demo.Purple(i) ? new Color32(152,115,208,255) : FloatingDemoCourse.HoldColor(hand),lightWhenHeld:hand>=0);
                feedback.Add(reaction);
            }
            SpawnPickups();
            var settings=new ClimbPrototypeSettings();
            settings.autoGrab = true;
            gripSettings=settings;
            Motor=new VerticalClimbMotor(settings,new PrototypeGripProvider(settings),this,Holds.Count-1,Layout.GoalHeight);
            if(layout is PersonalizedCourse personal){AffectedHand=personal.Input.affectedSide=="left"?0:personal.Input.affectedSide=="right"?1:-1;Motor.Challenge=new ChallengeGate(personal.Pairs);Motor.PullLimit=RuntimePullLimitFor;}
            input=gameObject.AddComponent<ClimbXRInput>();input.gameFrame=transform;
            // Test overlay ("HOLD TEST"): Xcode Debug configuration only, never in Release builds.
            if(SuperVision.ReachAmplification.ReachAmplificationLink.DebugBuild())gameObject.AddComponent<HoldContactDiagnostic>().Run=this;
            RefreshFeedback();
        }
        // Walks from the gap's opening straight back, keeping the item a clearance away from
        // every rock triangle, and returns the deepest spot reached. It may slide up or down
        // within the gap to follow it. False when the opening itself is blocked.
        static bool DeepestFreeSpot(Vector3[] vertices,int[] triangles,Vector3 entry,float maxDepth,float minY,float maxY,out Vector3 spot)
        {
            spot=entry;
            float radius=FloatingDemoCourse.PickupDiameter*.5f+FloatingDemoCourse.PickupClearance;
            float endZ=entry.z+FloatingDemoCourse.PickupEntryForward+maxDepth;
            var low=new Vector3(entry.x-radius,minY-radius,entry.z-radius);
            var high=new Vector3(entry.x+radius,maxY+radius,endZ+radius);
            var near=new List<int>();
            for(int i=0;i+2<triangles.Length;i+=3)
            {
                Vector3 a=vertices[triangles[i]],b=vertices[triangles[i+1]],c=vertices[triangles[i+2]];
                if(Mathf.Max(a.x,Mathf.Max(b.x,c.x))<low.x || Mathf.Min(a.x,Mathf.Min(b.x,c.x))>high.x ||
                   Mathf.Max(a.y,Mathf.Max(b.y,c.y))<low.y || Mathf.Min(a.y,Mathf.Min(b.y,c.y))>high.y ||
                   Mathf.Max(a.z,Mathf.Max(b.z,c.z))<low.z || Mathf.Min(a.z,Mathf.Min(b.z,c.z))>high.z)continue;
                near.Add(i);
            }
            bool Free(Vector3 p)
            {
                foreach(int i in near)
                    if((p-ClosestOnTriangle(p,vertices[triangles[i]],vertices[triangles[i+1]],vertices[triangles[i+2]])).sqrMagnitude<radius*radius)return false;
                return true;
            }
            // Nearest free height to `around` at this depth, or NaN.
            float FreeHeight(float z,float around)
            {
                for(float offset=0;offset<=maxY-minY;offset+=.01f)
                    foreach(float y in new[]{around+offset,around-offset})
                        if(y>=minY && y<=maxY && Free(new Vector3(entry.x,y,z)))return y;
                return float.NaN;
            }
            float height=FreeHeight(entry.z,entry.y);
            if(float.IsNaN(height))return false;
            spot=new Vector3(entry.x,height,entry.z);
            for(float z=entry.z+.01f;z<=endZ;z+=.01f)
            {
                // Only a small slide per step, so the item cannot hop over a ledge.
                float next=float.NaN;
                foreach(float y in new[]{spot.y,spot.y+.01f,spot.y-.01f,spot.y+.02f,spot.y-.02f})
                    if(y>=minY && y<=maxY && Free(new Vector3(entry.x,y,z))){next=y;break;}
                if(float.IsNaN(next))break;
                spot=new Vector3(entry.x,next,z);
            }
            return true;
        }
        // Real-Time Collision Detection (Ericson), closest point on triangle abc to p.
        static Vector3 ClosestOnTriangle(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
        {
            Vector3 ab=b-a,ac=c-a,ap=p-a;
            float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);
            if(d1<=0 && d2<=0)return a;
            Vector3 bp=p-b; float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);
            if(d3>=0 && d4<=d3)return b;
            float vc=d1*d4-d3*d2;
            if(vc<=0 && d1>=0 && d3<=0)return a+ab*(d1/(d1-d3));
            Vector3 cp=p-c; float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);
            if(d6>=0 && d5<=d6)return c;
            float vb=d5*d2-d1*d6;
            if(vb<=0 && d2>=0 && d6<=0)return a+ac*(d2/(d2-d6));
            float va=d3*d6-d5*d4;
            if(va<=0 && d4-d3>=0 && d5-d6>=0)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
            float denominator=va+vb+vc;
            if(Mathf.Abs(denominator)<1e-12f)return a;
            return a+ab*(vb/denominator)+ac*(vc/denominator);
        }
        void SpawnPickups()
        {
            if(!(Layout is FloatingDemoCourse route) || pickupPrefabs==null)return;
            // The assembled rock mesh shares the holds' local frame (DemoRopeTraverse).
            var rock=movingRoot.TryGetComponent<MeshFilter>(out var rockFilter) ? rockFilter.sharedMesh : null;
            Vector3[] rockVertices=rock!=null ? rock.vertices : null; int[] rockTriangles=rock!=null ? rock.triangles : null;
            foreach(var placement in route.PickupPlacements)
            {
                var prefab=placement.Kind<pickupPrefabs.Length ? pickupPrefabs[placement.Kind] : null;
                if(prefab==null)continue;
                // PickupPreview animates its own local transform from the values captured in
                // Awake, so position and size live on this holder instead.
                var holder=new GameObject($"Pickup_{pickups.Count+1:00}").transform;
                holder.SetParent(movingRoot,false);
                var spot=placement.Position;
                if(rockVertices!=null)
                {
                    // Try every sideways spot the measured reach supports, farthest first, and
                    // keep the one that goes deepest into the gap.
                    float span=placement.HoldX-placement.Entry.x; int steps=Mathf.CeilToInt(Mathf.Abs(span)/.02f); bool found=false;
                    for(int step=0;step<=steps;step++)
                    {
                        var entry=placement.Entry; entry.x+=steps==0 ? 0 : span*step/steps;
                        if(!DeepestFreeSpot(rockVertices,rockTriangles,entry,placement.MaxDepth,placement.MinY,placement.MaxY,out var candidate))continue;
                        if(!found || candidate.z>spot.z+.005f){spot=candidate;found=true;}
                    }
                }
                holder.localPosition=spot;
                var item=Instantiate(prefab,holder);
                var preview=item.GetComponent<SuperVision.Pickups.PickupPreview>();
                if(preview==null){Destroy(holder.gameObject);continue;}
                // Hands are tested by distance below; the prefab's trigger is unused.
                foreach(var collider in item.GetComponentsInChildren<Collider>(true))collider.enabled=false;
                float size=0;
                foreach(var filter in item.GetComponentsInChildren<MeshFilter>(true))
                {
                    if(filter.sharedMesh==null)continue;
                    var bounds=filter.sharedMesh.bounds;
                    var toHolder=holder.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                    for(int c=0;c<8;c++)
                    {
                        var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3((c&1)==0?-1:1,(c&2)==0?-1:1,(c&4)==0?-1:1));
                        size=Mathf.Max(size,toHolder.MultiplyPoint3x4(corner).magnitude*2);
                    }
                }
                if(size>.0001f)holder.localScale=Vector3.one*(PickupDiameter/size);
                pickups.Add(preview);
            }
        }
        // World centres of the items that can still be taken, for the amplifier's targets.
        public void CopyActivePickupCentres(List<Vector3> centres)
        {
            foreach(var pickup in pickups)
                if(pickup!=null && !pickup.IsCollecting && pickup.gameObject.activeInHierarchy)centres.Add(pickup.transform.parent.position);
        }
        void CollectPickups(ClimbHandFrame left,ClimbHandFrame right)
        {
            foreach(var pickup in pickups)
            {
                if(pickup==null || pickup.IsCollecting || !pickup.gameObject.activeSelf)continue;
                var centre=pickup.transform.parent.position;
                if((left.tracked && (transform.TransformPoint(left.contact)-centre).sqrMagnitude<=PickupTouchRadius*PickupTouchRadius) ||
                   (right.tracked && (transform.TransformPoint(right.contact)-centre).sqrMagnitude<=PickupTouchRadius*PickupTouchRadius))
                {
                    pickup.PreviewCollect();
                    RaisePickupTaken((int)pickup.PickupKind,pickup.PlaceholderAmount);
                }
            }
        }
        public void ResetStageStart()
        {
            crossJumps?.Suspend();
            Motor.ResetToCheckpoint();
            Tutorial?.ResetToCheckpoint(); approachingSummit?.ResetToCheckpoint();
            Summit=null; launcherEngaged=false;
            summitBackdrop?.ShowCharge(null,null);
            movingRoot.localPosition=Vector3.zero;
            HasGrabbed=false;
        }
        // Keep planner reach proofs unchanged; only the runtime pull allowance grows.
        // Evaluate the live cap each time because real-palm support can lower it.
        public float RuntimePullLimitFor(int hold) => Layout is PersonalizedCourse personal
            ? Mathf.Min(Layout.GoalHeight,personal.PullLimitFor(hold)+AdditionalHoldPullDistance)
            : Layout.GoalHeight;
        public void SetPaused(bool paused)
        {
            if(IsPaused==paused)return;
            IsPaused=paused;
            // Reset history on both edges: no paused motion or stale velocity earns rise.
            Rope?.StoneRun?.SetPaused(paused || Rope.Phase!=DemoRopeTraverse.Stage.ApproachStone);
            Rope?.MainRun?.SetPaused(paused || Rope.Phase != DemoRopeTraverse.Stage.Main);
            crossJumps?.Suspend();
            Motor?.Suspend();AvailableSummit?.Suspend(); Tutorial?.Suspend(); Rope?.ResetGrip();
            summitBackdrop?.ShowCharge(null,null);
            RefreshFeedback();
        }
        public void ResetTrackedHands() {
            crossJumps?.Suspend();
            input?.ClearFrames(); latestLeft=latestRight=default; Motor?.Suspend(); AvailableSummit?.Suspend(); Tutorial?.Suspend();
            summitBackdrop?.ShowCharge(null,null);
        }
        // Explicit development input adapter. Never enabled by ordinary app startup.
        public void SetSimulatedHands(ClimbHandFrame left,ClimbHandFrame right){UsedSimulatedInput=true;mockLeft=left;mockRight=right;}
        System.Collections.IEnumerator Start()
        {
            // Model variants are instantiated by ClimbingHold.Start. Fit only this fixture's
            // instances after that lifecycle; never alter the shared prefab or model assets.
            while(Holds.Count==0 || !Holds[0].gameObject.activeInHierarchy) yield return null;
            yield return null;
            foreach(var hold in Holds)
            {
                bool found=false;Bounds bounds=default;
                var visual=hold.transform.Find("Visual")??hold.transform;
                foreach(var renderer in visual.GetComponentsInChildren<Renderer>(true))
                {
                    // Intro presentation uses forceRenderingOff and leaves the selected
                    // renderer enabled. Keep excluding intentionally disabled alternate
                    // model variants so they cannot distort the fitted hold size.
                    if(!renderer.enabled || renderer is ParticleSystemRenderer)continue;
                    if(!found){bounds=renderer.bounds;found=true;}else bounds.Encapsulate(renderer.bounds);
                }
                if(found && bounds.size.magnitude>.001f)
                {
                    float size=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
                    if (hold.UsesAuthoredVariant)
                    {
                        var oriented = hold.gameObject.AddComponent<OrientedHoldContact>();
                        oriented.Fit();
                        var dimensions = Vector3.Scale(oriented.LocalBounds.size,hold.transform.lossyScale);
                        size = Mathf.Max(dimensions.x,Mathf.Max(dimensions.y,dimensions.z));
                    }
                    hold.transform.localScale*=(hold.IsCrossHold ? CrossHoldSize : hold.UsesAuthoredVariant ? NewBasicHoldSize : HoldVisualSize)/size;
                }
            }
            using (var mounting = Layout is FloatingDemoCourse floating &&
                (summitBackdrop == null || summitBackdrop.Demo == DemoTerrain.Islands)
                ? new AuthoredHoldMountSurface(floating,movingRoot) : null)
            {
                for(int i=0;i<Holds.Count;i++) {
                    var contact=Holds[i].GetComponent<OrientedHoldContact>() ?? Holds[i].gameObject.AddComponent<OrientedHoldContact>();
                    contact.Fit();
                    if (Holds[i].UsesAuthoredVariant)
                    {
                        float depth = contact.LocalBounds.size.z * Mathf.Abs(Holds[i].transform.lossyScale.z);
                        Holds[i].EnsureMinimumDepth(depth,.035f);
                        contact.Fit();
                    }
                    if(Layout is PersonalizedCourse personal)personal.FitContact(i,contact,movingRoot,MountOverlapFor(i));
                    else contact.Mount(Layout.FacetFor(i),movingRoot,MountOverlapFor(i));
                    if(Holds[i].UsesAuthoredVariant ||
                       (i==0 && Layout is FloatingDemoCourse arrival && arrival.HasRopeArrival))
                        mounting?.Seat(contact,MountOverlapFor(i));
                    if (Holds[i].IsCrossHold) contact.UseMeshSurface();
                    contacts.Add(contact);
                    var back=contact.LocalBounds.center; back.z=contact.LocalBounds.max.z;
                    feedback[i].ConfigureApproachAnchor(contact.transform.TransformPoint(back));
                }
            }
            MinimumSummitHeight=Layout.Bounds.max.y;
            foreach(var contact in contacts) {
                var bounds=contact.LocalBounds;
                for(int c=0;c<8;c++) {
                    var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3((c&1)==0?-1:1,(c&2)==0?-1:1,(c&4)==0?-1:1));
                    float top=movingRoot.InverseTransformPoint(contact.transform.TransformPoint(corner)).y;
                    MinimumSummitHeight=Mathf.Max(MinimumSummitHeight,top+gripSettings.contactPadding+SummitHoldClearance);
                }
            }
            crossJumps = gameObject.AddComponent<CrossHoldJumps>();
            crossJumps.Initialize(this, gripSettings);
            Physics.SyncTransforms();
            VisualsFitted = true;
            // Mount and measure the original mesh at full scale before any visual
            // growth. Measuring a shrunken mesh inflates the fitted hold root.
            if (hideHoldsWhileFitting) {
                ApplyHoldGrowth();
                SetHoldRenderersHidden(false);
                hideHoldsWhileFitting = false;
            }
            RefreshFeedback();
        }
        CrossHoldJumps crossJumps;
        void LateUpdate()
        {
            // The selected mesh is spawned by ClimbingHold.Start.
            if (hideHoldsWhileFitting) SetHoldRenderersHidden(true);
            if(Motor==null || IsPaused || completionSent)return;
            var left=UsedSimulatedInput?mockLeft:input.Read(0);var right=UsedSimulatedInput?mockRight:input.Read(1);
            latestLeft=left;latestRight=right;
            CollectPickups(left,right);
            double now=Time.realtimeSinceStartupAsDouble;
            var head=Camera.main;
            float headHeight=head!=null ? transform.InverseTransformPoint(head.transform.position).y : 0;
            if(crossJumps != null && crossJumps.Step(left,right,now,headHeight,Time.unscaledDeltaTime)) return;
            if(Rope == null && Tutorial!=null && !Tutorial.Completed && Summit==null && (launcherEngaged || Motor.Height < (summitBackdrop?.JumpHoldHeight ?? FloatingDemoCourse.JumpDeck) + .35f))
            {
                Tutorial.HeadHeight=headHeight; Tutorial.EstimatedShoulderDrop=estimatedShoulderDrop;
                if(!launcherEngaged)
                {
                    var hold=summitBackdrop.TutorialHold;
                    Tutorial.UpdateApproach(transform.InverseTransformPoint(hold.FrontPoint(0)),
                        transform.InverseTransformPoint(hold.FrontPoint(1)),Vector3.zero);
                    Tutorial.MinimumPull=-Motor.Height;
                }
                Tutorial.Step(left,right,now,Time.unscaledDeltaTime);
                summitBackdrop.ShowCharge(Tutorial,summitBackdrop.TutorialHold);
                bool owns=(Tutorial.Grips.Held(0)>=0 && Tutorial.Grips.Held(1)>=0) ||
                    Tutorial.Phase==SummitTopOut.Stage.Jumping || Tutorial.GaugeVisible;
                if(owns || launcherEngaged || Tutorial.Completed)
                {
                    if(!launcherEngaged) Motor.Suspend();
                    launcherEngaged=true;
                    movingRoot.localPosition=Vector3.down*Motor.Height+Tutorial.Offset;
                    if(!owns || Tutorial.Completed)
                    {
                        Motor.ResumeFromLauncher(-movingRoot.localPosition.y);
                        Tutorial.RebaseAfterRelease();
                        launcherEngaged=false;
                    }
                    return;
                }
            }
            if (Rope != null)
            {
                Rope.Step(left,right,now,Time.unscaledDeltaTime);
                if (Rope.Phase == DemoRopeTraverse.Stage.Finished) FinishCourse();
                return;
            }
            float previousHeight=Motor.Height;
            if(Summit==null) {
                if(Layout is PersonalizedCourse generated && generated.Generated&&!Motor.Completed) {
                    for(int h=0;h<2;h++) {
                        int held=Motor.Grips.Held(h);var hand=h==0?left:right;
                        if((AffectedHand<0||h==AffectedHand)&&held>=0&&hand.tracked&&hand.measurementPalmKnown)generated.ConstrainRealPull(held,h,Motor.Height,hand.measurementPalm);
                        if(h==0)left=hand;else right=hand;
                    }
                }
                Motor.Step(left,right,now);
                HasGrabbed |= Motor.Grips.Held(0)>=0 || Motor.Grips.Held(1)>=0;
                if(Motor.Height>previousHeight && Motor.Owner>=0)usedHolds.Add(Motor.Grips.Held(Motor.Owner));
                if(HasSummit && summitBackdrop.IsBuilt && (Motor.Challenge?.Complete??true)) {
                    var a=summitBackdrop.SummitEdgeStart-Vector3.up*Motor.Height;
                    var b=summitBackdrop.SummitEdgeEnd-Vector3.up*Motor.Height;
                    // Seat-relative eye clearance; movement of scenery preserves live HMD tracking.
                    float landingHeight = summitBackdrop.SummitLanding.y - Motor.Height;
                    var landing=new Vector3(0,-(landingHeight+summitEyeClearance),-summitBackdrop.SummitLanding.z);
                    if(approachingSummit==null)
                    {
                        approachingSummit=new SummitTopOut(a,b,landing,gripSettings,new PrototypeGripProvider(gripSettings),-summitHeadToChest + (Layout is FloatingDemoCourse ? .10f : 0),Layout is FloatingDemoCourse ? summitTravelSeconds*.5f : summitTravelSeconds);
                        approachingSummit.JumpEnabled=Layout is FloatingDemoCourse;
                        approachingSummit.MinimumPull=-Motor.Height;
                        if (summitBackdrop.SummitHold != null)
                            BindLongHold(approachingSummit,summitBackdrop.SummitHold);
                    }
                    else approachingSummit.UpdateApproach(a,b,landing);
                    approachingSummit.HeadHeight=headHeight; approachingSummit.EstimatedShoulderDrop=estimatedShoulderDrop;
                    approachingSummit.Step(left,right,now,Time.unscaledDeltaTime);
                    if(approachingSummit.Grips.Held(0)>=0 && approachingSummit.Grips.Held(1)>=0) {
                        Summit=approachingSummit;Motor.Suspend();
                    }
                }
            } else { Summit.HeadHeight=headHeight; Summit.EstimatedShoulderDrop=estimatedShoulderDrop; Summit.Step(left,right,now,Time.unscaledDeltaTime); }
            // A brush of the edge must not permanently take ordinary holds away.
            if(Summit!=null && Summit.Phase!=SummitTopOut.Stage.Automatic &&
                Summit.Phase!=SummitTopOut.Stage.Jumping && !Summit.Completed &&
                Summit.Grips.Held(0)<0 && Summit.Grips.Held(1)<0)
            {
                Motor.ResumeFromSummit(Motor.Height-Summit.Offset.y);
                Summit.ResetToCheckpoint(); Summit=null;
            }
            movingRoot.localPosition=Vector3.down*Motor.Height+(Summit?.Offset??Vector3.zero);
            if(summitBackdrop!=null) summitBackdrop.ShowCharge(Summit,summitBackdrop.SummitHold);
            RefreshFeedback();
            if(HasSummit ? Summit!=null && Summit.Completed : Motor.Completed)
            {
                if (preparedRope != null)
                {
                    Rope=preparedRope;
                    Rope.EnterRest();
                }
                else FinishCourse();
            }
        }
        void OnDestroy()
        {
            if(summitDecoration!=null)Destroy(summitDecoration);
        }
        public bool CanSkipToFirstCheckpoint => Tutorial != null && Rope == null && preparedRope != null && summitBackdrop != null;
        public void SkipToFirstCheckpoint()
        {
            if (!CanSkipToFirstCheckpoint) return;
            var landing = summitBackdrop.SummitLanding;
            movingRoot.localPosition = new Vector3(0, -landing.y - summitEyeClearance, -landing.z);
            Rope = preparedRope;
            Rope.EnterRest();
        }

        void FinishCourse()
        {
            completionSent=true; IsPaused=true; Completed?.Invoke();
        }
        float[] courseVisibility;
        void RefreshFeedback()
        {
            if(Motor==null)return;
            bool initializeVisibility=courseVisibility==null;
            if(initializeVisibility)courseVisibility=new float[feedback.Count];
            for(int i=0;i<feedback.Count;i++)
            {
                // Challenge progress is guidance, never a visibility or contact lock.
                float target=1f;
                courseVisibility[i]=initializeVisibility?target:Mathf.MoveTowards(courseVisibility[i],target,Time.unscaledDeltaTime/.65f);
                bool held=Motor.Grips.Held(0)==i||Motor.Grips.Held(1)==i;
                bool Near(int hand) {
                    var f=LatestHand(hand); double age=Time.realtimeSinceStartupAsDouble-f.sourceTime;
                    return !IsPaused && f.tracked && age>=0 && age<=gripSettings.maximumGap && Distance(i,f.contact)<.13f;
                }
                if(Layout is FloatingDemoCourse demo && demo.HandFor(i)>=0)
                    feedback[i].SetApproach(Near(demo.HandFor(i)),Near(1-demo.HandFor(i)));
                feedback[i].SetCourseVisibility(courseVisibility[i]);
                feedback[i].SetState(held?HoldFeedbackState.Holding:Motor.Completed&&i==Motor.FinalHold?HoldFeedbackState.Completed:usedHolds.Contains(i)?HoldFeedbackState.Completed:HoldFeedbackState.Target);
            }
        }
    }
}
#endif
