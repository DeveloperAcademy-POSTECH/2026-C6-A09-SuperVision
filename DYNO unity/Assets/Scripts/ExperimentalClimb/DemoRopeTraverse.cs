#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.MountainMinimap;

namespace SuperVision.ExperimentalClimb
{
    // All interaction points use the same seated course frame as the original holds.
    public sealed class DemoRopeTraverse : MonoBehaviour
    {
        public enum Stage { Rest, Approach, Climb, Main, FinishLanding, Finished, ApproachStone }
        public Stage Phase { get; private set; }
        public bool Resting => Phase == Stage.Rest || Phase == Stage.Approach || (Phase==Stage.ApproachStone && !StoneRun.HasGrabbed);
        public const int Knots = 6;
        public int KnotCount { get; private set; } = Knots;
        public float Length => KnotCount*Pitch;
        public float Ascent => ropeMotor.Ascent;
        bool InMain => Phase==Stage.Main || Phase==Stage.FinishLanding || Phase==Stage.Finished;
        public float Progress => InMain ? 1 : Mathf.Clamp01(Ascent/Length);
        // Early handoff preserves the remaining height. Finish the presentation
        // with actual subsequent hold pulls, without snapping sky/music to the end.
        public float TransitionAscent => Mathf.Min(Length,Ascent+(InMain ? MainRun.Motor?.Height ?? 0 : 0));
        public const float Pitch = .20f;
        public int Climbed => ropeMotor.Climbed;
        public int LastHand => ropeMotor.LastHand;
        // Place the revealed rope at its final reachable depth. No scenery retreat or forced yaw.
        const float RopeDepth = .40f;
        float RopeRise => StoneRun!=null ? StoneRun.Layout.GoalHeight : 0;
        public Vector3 ActiveKnot => KnotPoint(ropeMotor.Target>=0?ropeMotor.Target:Climbed);
        Vector3 KnotPoint(int index)=>transform.InverseTransformPoint(destination.TransformPoint(new Vector3(0,RopeRise+.02f+(index==KnotCount ? RopeClimbMotor.BottomCenterOffset(Pitch) : index==KnotCount+1 ? Pitch*(KnotCount-1)+RopeClimbMotor.TopCenterOffset(Pitch) : Pitch*index),RopeDepth)));
        public CheckpointDioramaTouch CheckpointDiorama { get; private set; }
        public ExperimentalClimbRun MainRun { get; private set; }
        public ExperimentalClimbRun StoneRun {get;private set;}
        Mesh stoneMesh,mainMesh;
        Transform mainFrame;
        Transform scenery, destination;
        readonly Dictionary<Material,Material> ropeMaterials = new Dictionary<Material,Material>();
        public float DestinationOpacity { get; private set; }
        public float revealSeconds = 2f;
        const float HoldRevealSeconds = .9f;
        Vector3 checkpoint, ropeBase, approachEnd, summitEnd;
        Material rockMaterial;

        Renderer[] bottomRenderers=System.Array.Empty<Renderer>();
        Renderer[] topRenderers=System.Array.Empty<Renderer>();
        readonly Transform[] knots=new Transform[Knots];
        readonly Renderer[][] knotRenderers=new Renderer[Knots][];
        MaterialPropertyBlock knotBlock;
        AudioSource interactionAudio;
        AudioClip landing, ropeGrab;
        double checkpointUntil;
        public bool ShowCheckpointFlag => Time.unscaledTimeAsDouble < checkpointUntil;
        public int GrippedHand => ropeMotor.Hand;
        GameObject checkpointMarker;
        Vector3 checkpointLanding;
        bool secondCheckpoint;
        float travel;
        RopeClimbMotor ropeMotor=new RopeClimbMotor(Knots,Pitch);
        public void Prepare(Transform moving, ClimbBackdropView wall, GameObject prefab)
        {
            knotBlock=new MaterialPropertyBlock();
            scenery = moving;
            var emitter=new GameObject("Climb interaction audio");
            emitter.transform.SetParent(transform,false);
            interactionAudio=emitter.AddComponent<AudioSource>();
            interactionAudio.playOnAwake=false;
            interactionAudio.spatialBlend=1;
            interactionAudio.minDistance=.65f;
            interactionAudio.dopplerLevel=0;
            ropeGrab=Resources.Load<AudioClip>("ClimbingAudio/rope_grab");
            landing=Resources.Load<AudioClip>("ClimbingAudio/IslandLanding");
            destination = new GameObject("Prepared rope and final island").transform;
            destination.SetParent(moving,false);
            destination.gameObject.SetActive(false);
            rockMaterial = new Material(wall.GetComponent<MeshRenderer>().sharedMaterial);
            rockMaterial.SetFloat("_UseRockUV", 0f);
            rockMaterial.SetFloat("_Reveal",1.1f); rockMaterial.SetFloat("_RevealTopY",4);
            rockMaterial.SetFloat("_Opacity",1); rockMaterial.SetFloat("_ZWrite",1); rockMaterial.renderQueue=2000;


            var tutorial = (FloatingDemoCourse)GetComponent<ExperimentalClimbRun>().Layout;
            KnotCount=tutorial.MainCourse ? Knots : Knots-2;
            ropeMotor=new RopeClimbMotor(KnotCount,Pitch);
            checkpointLanding=wall.SummitLanding;
            secondCheckpoint=tutorial.MainCourse;
            // Tutorial companion is created after its rock finishes rising. The
            // next checkpoint keeps its existing visibility during the climb.
            if(secondCheckpoint) ShowCheckpointCharacter();
            var route = tutorial.ReachPlan != null
                ? tutorial.ReachPlan.PreparedCourse(tutorial.LongReach, main: true, final: tutorial.MainCourse)
                : new FloatingDemoCourse(tutorial.LongReach,true,tutorial.MainCourse);
            if(tutorial.MainCourse)
            {
                var stone = tutorial.ReachPlan != null
                    ? tutorial.ReachPlan.PreparedCourse(tutorial.LongReach, main: true, stone: true)
                    : new FloatingDemoCourse(tutorial.LongReach,true,approachStone:true);
                var frame=new GameObject("Summit departure holds");
                frame.transform.SetParent(transform,false);
                frame.SetActive(false);
                var body=new GameObject("Rope base stone");
                body.transform.SetParent(frame.transform,false);
                stoneMesh=stone.BuildIslands(stone[stone.Count-1].position.y+.06f);
                body.AddComponent<MeshFilter>().sharedMesh=stoneMesh;
                var stoneRenderer = body.AddComponent<MeshRenderer>();
                stoneRenderer.sharedMaterial = rockMaterial;
                FloatingRockLibrary.ApplyStone(stoneRenderer);
                StoneRun=frame.AddComponent<ExperimentalClimbRun>();
                StoneRun.estimatedShoulderDrop=GetComponent<ExperimentalClimbRun>().estimatedShoulderDrop;
                StoneRun.Initialize(prefab,body.transform,stone);
            }
            mainFrame = new GameObject(route.FinalIsland ? "Upper islands" : "Lower islands").transform;
            mainFrame.SetParent(destination,false);
            mainFrame.gameObject.SetActive(false);
            mainFrame.localPosition = new Vector3(0,RopeRise+Length,RopeDepth-.40f);
            var rocks = new GameObject("Climbable floating stones").transform;
            rocks.SetParent(mainFrame,false);
            float deck=route[route.Count-1].position.y+.33f;
            mainMesh = route.BuildIslands(deck);
            rocks.gameObject.AddComponent<MeshFilter>().sharedMesh = mainMesh;
            var islandRenderer = rocks.gameObject.AddComponent<MeshRenderer>();
            islandRenderer.sharedMaterial = rockMaterial;
            FloatingRockLibrary.ApplyStone(islandRenderer);
            MainRun = mainFrame.gameObject.AddComponent<ExperimentalClimbRun>();
            MainRun.estimatedShoulderDrop=GetComponent<ExperimentalClimbRun>().estimatedShoulderDrop;
            MainRun.pickupPrefabs=GetComponent<ExperimentalClimbRun>().pickupPrefabs;
            MainRun.PickupTaken+=GetComponent<ExperimentalClimbRun>().RaisePickupTaken;
            MainRun.Initialize(prefab,rocks,route);
            var stageWall=rocks.gameObject.AddComponent<ClimbBackdropView>();
            stageWall.BuildStageHolds(route,deck);
            MainRun.EnableSummit(stageWall);
            for(int metres=route.FinalIsland ? 10 : 5; metres<=(route.FinalIsland ? 20 : 8); metres+=5)
            {
                float markY=route[0].position.y+metres-route.StartMetres;
                int index=0;
                while(index+1<route.Count && Mathf.Abs(route[index+1].position.y-markY)<Mathf.Abs(route[index].position.y-markY)) index++;
                Vector3 point = route[index].position;
                // Attach alongside the grip on its stone, clear of the climbing line.

                var facet=route.FacetFor(index);
                if(markY < route[facet.First].position.y-.095f ||
                    markY > route[facet.First+facet.Count-1].position.y+.07f)
                {
                    var support=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(support.GetComponent<Collider>());
                    support.transform.SetParent(rocks,false);
                    support.transform.localPosition=new Vector3(.20f,markY,point.z+.045f);
                    support.transform.localScale=new Vector3(.22f,.14f,.11f);
                    support.GetComponent<Renderer>().sharedMaterial=rockMaterial;
                }
                Sign(rocks,new Vector3(.19f,markY,point.z-.012f),metres+" m",.14f);
            }

            // Each middle FBX supplies one visual and one climbable grip.
            float y = RopeRise+.02f - Pitch*.5f;
            bottomRenderers=AddSegment("RopeBottom",y-RopeClimbMotor.BottomLength,RopeClimbMotor.BottomLength).GetComponentsInChildren<Renderer>(true);
            for (int i=0;i<KnotCount;i++)
            {
                var piece=AddSegment("RopeMiddle",y+i*Pitch,Pitch);
                var knot=new GameObject("Grip "+(i+1)).transform;
                knot.SetParent(destination,false);
                knot.localPosition=new Vector3(0,y+(i+.5f)*Pitch,RopeDepth);
                piece.SetParent(knot,true);
                knots[i]=knot;
                knotRenderers[i]=piece.GetComponentsInChildren<MeshRenderer>(true);
            }
            topRenderers=AddSegment("RopeTop",y+Length,RopeClimbMotor.TopLength(Pitch)).GetComponentsInChildren<Renderer>(true);
            SetDestinationHoldGrowth(0);
            SetDestinationOpacity(0);
        }
        static void Sign(Transform parent, Vector3 point,string label,float width)
        {
            var board=GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(board.GetComponent<Collider>());
            board.transform.SetParent(parent,false);
            board.transform.localPosition=point;
            board.transform.localScale=new Vector3(width,.055f,1);
            var renderer=board.GetComponent<Renderer>();
            var material=new Material(Resources.Load<Shader>("MinimapCallout"));
            material.mainTexture=Resources.Load<Texture2D>("CourseHints/"+label.Replace(" ",""));
            renderer.sharedMaterial=material;
            board.AddComponent<CourseLabelMaterial>().Owned=material;
        }
        public void ShowCheckpointCharacter()
        {
            if(checkpointMarker==null && scenery!=null)
                checkpointMarker=CheckpointCharacterMarker.Place(scenery,checkpointLanding,secondCheckpoint);
        }
        public void EnterRest()
        {
            checkpoint = scenery.localPosition;
            ropeBase = -checkpoint;
            destination.localPosition = ropeBase;


            // EnterRest runs once, when top-out commits this island as the return point.
            Sound(landing,transform.position-transform.up*.9f,.70f);
            checkpointUntil=Time.unscaledTimeAsDouble+1.8;
            // Both checkpoints wait for a fresh diorama touch; companions were
            // already placed in Prepare, so do not recreate the old trail sign.
            WaitForDiorama();
        }
        void SetDestinationOpacity(float alpha)
        {
            DestinationOpacity = alpha;
            bool solid=alpha>=1;
            float terrainAlpha=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1,alpha));
            if(mainFrame.gameObject.activeSelf != (terrainAlpha>0)) mainFrame.gameObject.SetActive(terrainAlpha>0);
            rockMaterial.SetFloat("_Opacity",terrainAlpha);
            rockMaterial.SetFloat("_ZWrite",solid?1:0);
            rockMaterial.renderQueue=solid?2000:3000;
            foreach(var material in ropeMaterials.Values)
            {
                material.SetFloat("_Opacity",alpha);
                material.SetFloat("_ZWrite",solid?1:0);
                material.renderQueue=solid?2000:3000;
            }
        }
        void SetDestinationHoldGrowth(float progress)
        {
            MainRun.Wall.SetLongHoldReveal(progress);
            MainRun.SetHoldGrowth(progress);
            StoneRun?.SetHoldGrowth(progress);
        }
        Transform AddSegment(string name,float bottom,float height)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(destination,false);
            var model = Instantiate(Resources.Load<GameObject>("DemoRope/"+name),holder,false);
            foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots=renderer.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                {
                    var original=slots[i];
                    if(original==null) continue;
                    if(!ropeMaterials.TryGetValue(original,out var fade))
                    {
                        fade=new Material(Resources.Load<Shader>("DemoRopeFade"));
                        fade.color=original.color;
                        fade.mainTexture=original.mainTexture;
                        fade.mainTextureScale=original.mainTextureScale;
                        fade.mainTextureOffset=original.mainTextureOffset;
                        ropeMaterials.Add(original,fade);
                    }
                    slots[i]=fade;
                }
                renderer.sharedMaterials=slots;
            }
            Bounds bounds = default; bool found = false;
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var b = filter.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    var p=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    var v=holder.InverseTransformPoint(filter.transform.TransformPoint(p));
                    if(found) bounds.Encapsulate(v); else { bounds=new Bounds(v,Vector3.zero); found=true; }
                }
            }
            if(!found || bounds.size.y < .0001f) throw new System.InvalidOperationException("Missing upright mesh: "+name);
            float scale=height/bounds.size.y;
            holder.localScale=Vector3.one*scale;
            holder.localPosition=new Vector3(0,bottom,RopeDepth)-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)*scale;
            return holder;
        }
        void WaitForDiorama()
        {
            if(CheckpointDiorama!=null) { CheckpointDiorama.Dispose(); Release(CheckpointDiorama.gameObject); CheckpointDiorama=null; }
            Phase=Stage.Rest; travel=0; ResetGrip(); ropeMotor.Reset();
            destination.localRotation=Quaternion.identity;
            SetDestinationHoldGrowth(0);
            SetDestinationOpacity(0); destination.gameObject.SetActive(false);
            if(StoneRun!=null) { StoneRun.SetPaused(true); StoneRun.gameObject.SetActive(false); }
            scenery.localPosition=checkpoint;
        }
        void EnsureCheckpointDiorama()
        {
            if(CheckpointDiorama!=null)return;
            var maps=GetComponentInParent<MountainMapPublisher>();
            if(maps==null || maps.MapRoot==null || Camera.main==null)return;
            var root=new GameObject("Checkpoint diorama touch");root.transform.SetParent(transform,false);
            var sequence=root.AddComponent<CheckpointDioramaTouch>();
            if(sequence.Initialize(maps,transform))CheckpointDiorama=sequence;
            else Destroy(root);
        }
        public void ReturnToCheckpoint()
        {
            if(MainRun.Rope!=null) { MainRun.Rope.ReturnToCheckpoint(); return; }
            if(Phase==Stage.ApproachStone)
            {
                StoneRun.ResetStageStart();
                WaitForDiorama();
                return;
            }
            if(Phase==Stage.Main || Phase==Stage.FinishLanding)
            {
                if(MainRun.IsCompleted) return;
                MainRun.ResetStageStart();
                scenery.localPosition=summitEnd;
                return;
            }
            if(Phase==Stage.Climb)
            {
                ResetGrip(); ropeMotor.Reset();
                Phase=Stage.Climb; travel=0;
                scenery.localPosition=approachEnd;
                return;
            }


            WaitForDiorama();
        }
        void Sound(AudioClip clip,Vector3 position,float gain)
        {
            if(interactionAudio==null || clip==null)return;
            interactionAudio.transform.position=position;
            interactionAudio.PlayOneShot(clip,gain);
        }
        void ShadeRope(int knot,Vector3 worldPoint,bool touching)
        {
            if(knot<0||knot>KnotCount+1)return;
            var local=transform.InverseTransformPoint(worldPoint);
            var axis=KnotPoint(knot); axis.y=local.y;
            worldPoint=transform.TransformPoint(axis);
            foreach(var renderer in knot==KnotCount ? bottomRenderers : knot==KnotCount+1 ? topRenderers : knotRenderers[knot])
            {
                renderer.GetPropertyBlock(knotBlock);
                // Relative position follows the moving scenery without shading neighbouring segments.
                var p=worldPoint-renderer.transform.position;
                knotBlock.SetVector("_RopeContact",new Vector4(p.x,p.y,p.z,touching?1:0));
                renderer.SetPropertyBlock(knotBlock);
            }
        }
        public void ResetGrip()
        {
            ShadeRope(ropeMotor.Target,Vector3.zero,false);
            ropeMotor.Release();
            CheckpointDiorama?.SuspendInput();
        }
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now,float dt)
        {
            if(Phase==Stage.ApproachStone)
            {
                scenery.localPosition=checkpoint+StoneRun.MovingRoot.localPosition;
                if(StoneRun.IsCompleted)
                {
                    StoneRun.transform.SetParent(scenery,true);
                    approachEnd=scenery.localPosition;
                    Phase=Stage.Climb;
                }
                return;
            }
            if(Phase==Stage.Main)
            {
                // Carry the previous terrain through the next run in its own heading.
                scenery.localPosition=summitEnd+mainFrame.localRotation*MainRun.MovingRoot.localPosition;
                if(MainRun.IsCompleted) Phase=Stage.Finished;
                return;
            }
            if(Phase==Stage.FinishLanding)
            {
                travel+=Mathf.Min(dt,.05f);
                float t=Mathf.SmoothStep(0,1,Mathf.Clamp01(travel/1.4f));
                var offset=new Vector3(0,-1.03f,-1f)*t;
                mainFrame.localPosition=offset;
                scenery.localPosition=summitEnd+Vector3.down*MainRun.Motor.Height+offset;
                if(t>=1) Phase=Stage.Finished;
                return;
            }
            if (Phase==Stage.Rest)
            {
                EnsureCheckpointDiorama();
                if(CheckpointDiorama==null)return;
                CheckpointDiorama.Step(left,right,now,dt);
                if(CheckpointDiorama.Complete)
                {
                    destination.gameObject.SetActive(true);
                    if(StoneRun!=null)StoneRun.gameObject.SetActive(true);
                    Phase=Stage.Approach;travel=0;
                }
                return;
            }
            if(Phase==Stage.Approach)
            {
                travel+=Mathf.Clamp(dt,0,.05f);
                float rockDuration = Mathf.Max(.1f, revealSeconds);
                if (DestinationOpacity < 1f)
                    SetDestinationOpacity(DioramaEntrySequence.Ease(Mathf.Clamp01(travel / rockDuration)));

                // Grow holds only after the rock has fully appeared.
                float holdProgress = Mathf.Clamp01((travel - rockDuration) / HoldRevealSeconds);
                if (holdProgress > 0f) SetDestinationHoldGrowth(holdProgress);
                if (holdProgress >= 1f)
                {
                    if(StoneRun!=null) { Phase=Stage.ApproachStone; StoneRun.SetPaused(false); }
                    else { approachEnd=scenery.localPosition; Phase=Stage.Climb; }
                }
                return;
            }
            if(Phase!=Stage.Climb) return;
            if(MainRun!=null && MainRun.TryRopeArrival(transform,left,right,now))
            {
                EnterMain();
                return;
            }
            int oldTarget=ropeMotor.Target;
            int oldHand=ropeMotor.Hand;
            ropeMotor.Step(left,right,now,KnotPoint);
            if(ropeMotor.Hand>=0 && (ropeMotor.Hand!=oldHand || ropeMotor.Target!=oldTarget))
                Sound(ropeGrab,transform.TransformPoint((ropeMotor.Hand==0?left:right).contact),.55f);
            if(oldTarget!=ropeMotor.Target)ShadeRope(oldTarget,Vector3.zero,false);
            if(ropeMotor.Hand>=0)ShadeRope(ropeMotor.Target,transform.TransformPoint((ropeMotor.Hand==0?left:right).contact),true);
            scenery.localPosition=approachEnd+Vector3.down*Ascent;
            if(Climbed==KnotCount)
                EnterMain();
        }
        void EnterMain()
        {
            ResetGrip();
            summitEnd=scenery.localPosition;
            // Preserve the visible pose even when some rope travel remains.
            mainFrame.SetParent(transform,true);
            Phase=Stage.Main;
            MainRun.SetPaused(false);
        }
        static void Release(UnityEngine.Object value)
        {
            if(value==null)return;
#if UNITY_EDITOR
            if(!Application.isPlaying){DestroyImmediate(value);return;}
#endif
            Destroy(value);
        }
        void OnDestroy()
        {
            foreach(var material in ropeMaterials.Values) Release(material);
            if(CheckpointDiorama!=null) { CheckpointDiorama.Dispose(); Release(CheckpointDiorama.gameObject); }
            if(rockMaterial!=null) Release(rockMaterial);
            if(mainMesh!=null) Release(mainMesh);
            if(stoneMesh!=null) Release(stoneMesh);
            if(checkpointMarker!=null) Release(checkpointMarker);
        }
    }
}
#endif
