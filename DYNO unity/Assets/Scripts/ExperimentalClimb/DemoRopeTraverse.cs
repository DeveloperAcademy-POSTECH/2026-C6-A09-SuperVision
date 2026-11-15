#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // All interaction points use the same seated course frame as the original holds.
    public sealed class DemoRopeTraverse : MonoBehaviour
    {
        public enum Stage { Rest, Approach, Climb, Main, FinishLanding, Finished, ApproachStone }
        public Stage Phase { get; private set; }
        public bool Resting => Phase == Stage.Rest || Phase == Stage.Approach || (Phase==Stage.ApproachStone && !StoneRun.HasGrabbed);
        public const int Knots = 6;
        public float Ascent => Climbed*Pitch + pulled;
        public const float Pitch = .20f;
        public int Climbed { get; private set; }
        public int LastHand { get; private set; } = -1;
        public Vector3 PanelCenter(int hand) => PanelYaw * new Vector3(hand == 0 ? -.105f : .105f,-.13f,.40f);
        float RopeDepth => StoneRun!=null ? .40f : .92f;
        float RopeRise => StoneRun!=null ? FloatingDemoCourse.ApproachStoneRise : 0;
        public Vector3 ActiveKnot => transform.InverseTransformPoint(destination.TransformPoint(new Vector3(0,RopeRise+.02f + Pitch*Climbed,RopeDepth)));
        static readonly Quaternion DepartureTurn = Quaternion.Euler(0,6,0);
        // Moving one panel pitch along the arc puts the right palm at the former left palm.
        static readonly Quaternion PanelYaw=Quaternion.Euler(0,-28,0)*Quaternion.Euler(0,-2*Mathf.Atan2(.105f,.40f)*Mathf.Rad2Deg,0);
        public ExperimentalClimbRun MainRun { get; private set; }
        public ExperimentalClimbRun StoneRun {get;private set;}
        Mesh stoneMesh,mainMesh;
        Transform mainFrame;
        Transform scenery, destination;
        readonly Dictionary<Material,Material> ropeMaterials = new Dictionary<Material,Material>();
        public float DestinationOpacity { get; private set; }
        const float RevealSeconds = .8f;
        const float ApproachSeconds = 1.4f;
        const float AlignSeconds = 1.45f;
        Vector3 checkpoint, ropeBase, approachEnd, summitEnd, handAtGrab;
        GameObject panels;
        Material panelMaterial, rockMaterial;
        readonly Renderer[] palmRenderers=new Renderer[2];
        readonly float[] palmBlend=new float[2];
        readonly bool[] palmContact=new bool[2];
        MaterialPropertyBlock palmBlock;

        readonly Transform[] knots=new Transform[Knots];
        readonly Renderer[][] knotRenderers=new Renderer[Knots][];
        MaterialPropertyBlock knotBlock;
        AudioSource interactionAudio;
        AudioClip landing;
        double checkpointUntil;
        public bool ShowCheckpointFlag => Time.unscaledTimeAsDouble < checkpointUntil;
        public bool PalmContact(int hand) => palmContact[hand];
        public int GrippedHand => gripping;
        Mesh signMesh;
        Material signMaterial;
        float travel, pulled;
        double sampleTime;
        int gripping = -1;
        double releasedSince=-1;
        bool NearRope(ClimbHandFrame hand,double now)
        {
            if(!Fresh(hand,now)) return false;
            var offset=hand.contact-ActiveKnot;
            // A completed stroke leaves the hand at the preceding knot.
            offset.y-=Mathf.Clamp(offset.y,-Pitch,0);
            return offset.sqrMagnitude<=.14f*.14f;
        }
        public void Prepare(Transform moving, ClimbBackdropView wall, GameObject prefab)
        {
            knotBlock=new MaterialPropertyBlock();
            palmBlock=new MaterialPropertyBlock();
            scenery = moving;
            var emitter=new GameObject("Climb interaction audio");
            emitter.transform.SetParent(transform,false);
            interactionAudio=emitter.AddComponent<AudioSource>();
            interactionAudio.playOnAwake=false;
            interactionAudio.spatialBlend=1;
            interactionAudio.minDistance=.65f;
            interactionAudio.dopplerLevel=0;
            landing=Resources.Load<AudioClip>("ClimbingAudio/IslandLanding");
            destination = new GameObject("Prepared rope and final island").transform;
            destination.SetParent(moving,false);
            destination.gameObject.SetActive(false);
            rockMaterial = new Material(wall.GetComponent<MeshRenderer>().sharedMaterial);
            rockMaterial.SetFloat("_UseRockUV", 0f);
            rockMaterial.SetFloat("_Reveal",1.1f); rockMaterial.SetFloat("_RevealTopY",4);
            rockMaterial.SetFloat("_Opacity",1); rockMaterial.SetFloat("_ZWrite",1); rockMaterial.renderQueue=2000;


            var tutorial = (FloatingDemoCourse)GetComponent<ExperimentalClimbRun>().Layout;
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
            mainFrame.localPosition = new Vector3(0,RopeRise+Knots*Pitch,RopeDepth-.40f);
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
            AddSegment("RopeBottom",y-.16f,.16f);
            for (int i=0;i<Knots;i++)
            {
                var piece=AddSegment("RopeMiddle",y+i*Pitch,Pitch);
                var knot=new GameObject("Grip "+(i+1)).transform;
                knot.SetParent(destination,false);
                knot.localPosition=new Vector3(0,y+(i+.5f)*Pitch,RopeDepth);
                piece.SetParent(knot,true);
                knots[i]=knot;
                knotRenderers[i]=piece.GetComponentsInChildren<MeshRenderer>(true);
            }
            AddSegment("RopeTop",y+Knots*Pitch,Pitch*.5f+.02f);
            SetDestinationOpacity(0);
            if(StoneRun!=null) return;
            panels = new GameObject("Two palm departure panels");
            panels.SetActive(false);
            panels.transform.SetParent(transform,false);
            panelMaterial = new Material(Resources.Load<Shader>("DemoPalmPanel"));
            panelMaterial.color = new Color(1,1,1,.32f);
            for(int hand=0;hand<2;hand++)
            {
                var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(panel.GetComponent<Collider>());
                panel.transform.SetParent(panels.transform,false);
                panel.transform.localPosition = PanelCenter(hand);
                panel.transform.localRotation = PanelYaw;
                panel.transform.localScale = new Vector3(hand==0 ? .19f : -.19f,.20f,1);
                panel.GetComponent<Renderer>().sharedMaterial = panelMaterial;
                palmRenderers[hand]=panel.GetComponent<Renderer>();
            }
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
        public void EnterRest()
        {
            checkpoint = scenery.localPosition;
            ropeBase = -checkpoint;
            destination.localPosition = ropeBase;


            // EnterRest runs once, when top-out commits this island as the return point.
            Sound(landing,transform.position-transform.up*.9f,.70f);
            checkpointUntil=Time.unscaledTimeAsDouble+1.8;
            if(StoneRun!=null)
            {
                destination.localRotation=Quaternion.identity;
                destination.gameObject.SetActive(true);
                StoneRun.gameObject.SetActive(true);
                Phase=Stage.ApproachStone;
                StoneRun.SetPaused(false);
                return;
            }
            // Install the sign in the terrain frame. Its post reaches the actual summit deck.
            var signRoot=new GameObject("Summit trail sign").transform;
            signRoot.SetParent(scenery,false);
            signRoot.position=transform.TransformPoint(new Vector3(.04f,-.33f,.68f));
            signMaterial=new Material(rockMaterial);
            signMaterial.SetFloat("_TerrainColors",0);
            signMaterial.SetFloat("_Opacity",1);
            signMaterial.SetFloat("_ZWrite",1);
            signMaterial.renderQueue=2000;
            signMaterial.SetColor("_BaseColor",new Color(.65f,.40f,.20f));
            var post=GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(post.GetComponent<Collider>());
            post.transform.SetParent(signRoot,false);
            post.transform.localPosition=new Vector3(0,-.4f,.022f);
            post.transform.localScale=new Vector3(.035f,.84f,.026f);
            post.GetComponent<Renderer>().sharedMaterial=signMaterial;
            var outline=new Vector2[]{ new(-.15f,0),new(-.07f,.055f),new(.13f,.046f),new(.13f,-.046f),new(-.07f,-.055f) };
            var points=new List<Vector3>();
            var triangles=new List<int>();
            for(int k=0;k<outline.Length;k++)
            {
                int j=(k+1)%outline.Length;
                Vector3 a=outline[k], b=outline[j], thick=Vector3.forward*.025f;
                int n=points.Count;
                points.AddRange(new[]{Vector3.zero,a,b,thick,b+thick,a+thick,a,a+thick,b,b,a+thick,b+thick});
                for(int i=0;i<12;i++) triangles.Add(n+i);
            }
            signMesh=new Mesh {name="Carved trail arrow"};
            signMesh.SetVertices(points);signMesh.SetTriangles(triangles,0);signMesh.RecalculateNormals();
            signRoot.gameObject.AddComponent<MeshFilter>().sharedMesh=signMesh;
            signRoot.gameObject.AddComponent<MeshRenderer>().sharedMaterial=signMaterial;
            ReturnToCheckpoint();
        }
        void SetDestinationOpacity(float alpha)
        {
            DestinationOpacity = alpha;
            bool solid=alpha>=1;
            float terrainAlpha=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1,alpha));
            if(mainFrame.gameObject.activeSelf != (terrainAlpha>0)) mainFrame.gameObject.SetActive(terrainAlpha>0);
            MainRun.Wall.SetLongHoldReveal(terrainAlpha);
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
        static bool Fresh(ClimbHandFrame hand,double now) =>
            hand.tracked && now >= hand.sourceTime && now-hand.sourceTime <= .12;
        bool TouchesPanel(ClimbHandFrame frame,int hand,double now)
        {
            if (!Fresh(frame,now)) return false;
            var offset=(frame.measurementPalmKnown ? frame.measurementPalm : frame.contact)-PanelCenter(hand);
            return Mathf.Abs(offset.x)<=.105f && Mathf.Abs(offset.y)<=.11f && Mathf.Abs(offset.z)<=.065f;
        }
        public void ReturnToCheckpoint()
        {
            if(MainRun.Rope!=null) { MainRun.Rope.ReturnToCheckpoint(); return; }
            if(Phase==Stage.ApproachStone)
            {
                StoneRun.ResetStageStart();
                scenery.localPosition=checkpoint;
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
                ResetGrip(); Climbed=0; pulled=0; LastHand=-1;
                Phase=Stage.Climb; travel=0;
                scenery.localPosition=approachEnd;
                return;
            }


            scenery.localRotation=Quaternion.identity;
            destination.localRotation=PanelYaw;
            Phase=Stage.Rest; travel=0; ResetGrip(); Climbed=0; pulled=0; LastHand=-1;
            SetDestinationOpacity(0); destination.gameObject.SetActive(false);
            scenery.localPosition=checkpoint; panels.SetActive(true);
            ClearPalms();
        }
        void Sound(AudioClip clip,Vector3 position,float gain)
        {
            interactionAudio.transform.position=position;
            interactionAudio.PlayOneShot(clip,gain);
        }
        void ShadeRope(Vector3 worldPoint,bool touching)
        {
            if(Climbed>=Knots)return;
            var local=transform.InverseTransformPoint(worldPoint);
            var axis=ActiveKnot; axis.y=local.y;
            worldPoint=transform.TransformPoint(axis);
            foreach(var renderer in knotRenderers[Climbed])
            {
                renderer.GetPropertyBlock(knotBlock);
                // Relative position follows the moving scenery without shading neighbouring segments.
                var p=worldPoint-renderer.transform.position;
                knotBlock.SetVector("_RopeContact",new Vector4(p.x,p.y,p.z,touching?1:0));
                renderer.SetPropertyBlock(knotBlock);
            }
        }
        void ClearPalms()
        {
            for(int h=0;h<2;h++) { palmContact[h]=false; palmBlend[h]=0; ApplyPalm(h); }
        }
        void ApplyPalm(int h)
        {
            if(palmRenderers[h]==null)return;
            palmRenderers[h].GetPropertyBlock(palmBlock);
            palmBlock.SetFloat("_Contact",Mathf.SmoothStep(0,1,palmBlend[h]));
            palmRenderers[h].SetPropertyBlock(palmBlock);
        }
        public void ResetGrip()
        {
            if(gripping>=0) ShadeRope(Vector3.zero,false);
            gripping=-1; sampleTime=0; releasedSince=-1;
            if(Phase==Stage.Rest && panels!=null)
                ClearPalms();
        }
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now,float dt)
        {
            if(Phase==Stage.ApproachStone)
            {
                travel+=dt;
                if(DestinationOpacity<1) SetDestinationOpacity(Mathf.SmoothStep(0,1,travel/RevealSeconds));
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
                var camera=Camera.main;
                if(camera==null) return;
                var direction=transform.TransformPoint((PanelCenter(0)+PanelCenter(1))*.5f)-camera.transform.position;
                bool looking=Vector3.Dot(camera.transform.forward,direction.normalized)>.88f;
                float alpha=Mathf.MoveTowards(panelMaterial.color.a,looking?1f:.32f,dt*3);
                panelMaterial.color=new Color(1,1,1,alpha);
                for(int h=0;h<2;h++) {
                    palmContact[h]=looking && TouchesPanel(h==0?left:right,h,now);
                    palmBlend[h]=Mathf.MoveTowards(palmBlend[h],palmContact[h]?1:0,dt/(palmContact[h]?.15f:.25f));
                    ApplyPalm(h);
                }
                if(PalmContact(0) && PalmContact(1))
                { destination.gameObject.SetActive(true); Phase=Stage.Approach; travel=0; }
                return;
            }
            if(Phase==Stage.Approach)
            {
                travel+=Mathf.Min(dt,.05f);
                float alpha=Mathf.SmoothStep(0,1,Mathf.Clamp01(travel/RevealSeconds));
                float alignment=Mathf.SmoothStep(0,1,Mathf.Clamp01(travel/AlignSeconds));
                var turn=Quaternion.Slerp(Quaternion.identity,DepartureTurn,alignment);
                // The newly revealed route starts by the palms and settles along calibrated forward.
                destination.localRotation=Quaternion.Inverse(turn)*Quaternion.Slerp(PanelYaw,Quaternion.identity,alignment);
                scenery.localRotation=turn;
                if(DestinationOpacity<1) SetDestinationOpacity(alpha);
                panelMaterial.color=new Color(1,1,1,1-alpha);
                for(int h=0;h<2;h++) {
                    palmBlend[h]=Mathf.MoveTowards(palmBlend[h],1,dt/.15f); ApplyPalm(h);
                }
                if(alpha>=1 && panels.activeSelf) panels.SetActive(false);
                float progress=Mathf.Clamp01((travel-AlignSeconds)/ApproachSeconds);
                scenery.localPosition=turn*checkpoint+Vector3.back*.52f*Mathf.SmoothStep(0,1,progress);
                if(progress>=1)
                {
                    approachEnd=scenery.localPosition;
                    Phase=Stage.Climb;
                }
                return;
            }
            if(Phase!=Stage.Climb) return;
            if(gripping<0)
            {
                if(LastHand>=0 && !NearRope(left,now) && !NearRope(right,now))
                {
                    if(releasedSince<0) releasedSince=now;
                    if(now-releasedSince>=.25) LastHand=-1;
                }
                else releasedSince=-1;
                for(int h=0;h<2;h++)
                {
                    var f=h==0?left:right;
                    if(h==LastHand || !Fresh(f,now) || Vector3.Distance(f.contact,ActiveKnot)>.085f) continue;
                    gripping=h; handAtGrab=f.wrist; sampleTime=f.sourceTime;
                    ShadeRope(transform.TransformPoint(f.contact),true);
                    break;
                }
                return;
            }
            var hand=gripping==0?left:right;
            if(!Fresh(hand,now) || Vector3.Distance(hand.contact,ActiveKnot)>.14f)
            { ResetGrip(); return; }
            ShadeRope(transform.TransformPoint(hand.contact),true);
            if(hand.sourceTime<=sampleTime) return;
            double gap=hand.sourceTime-sampleTime;
            var delta=handAtGrab-hand.wrist;
            handAtGrab=hand.wrist; sampleTime=hand.sourceTime;
            if(gap>.12 || delta.magnitude>.15f || delta.magnitude/gap>2.5) { ResetGrip(); return; }
            pulled=Mathf.Clamp(pulled+delta.y,0,Pitch);
            scenery.localPosition=approachEnd+Vector3.down*(Climbed*Pitch+pulled);
            if(pulled<Pitch-.0001f) return;
            LastHand=gripping; ResetGrip(); Climbed++; pulled=0;
            if(Climbed==Knots)
            {
                // The last rope pull has already aligned the next run's frame with the player.
                summitEnd=scenery.localPosition;
                mainFrame.SetParent(transform,true);
                Phase=Stage.Main;
                MainRun.SetPaused(false);
            }
        }
        void OnDestroy()
        {
            foreach(var material in ropeMaterials.Values) Destroy(material);
            if(panels!=null) Destroy(panels);
            if(panelMaterial!=null) Destroy(panelMaterial);
            if(rockMaterial!=null) Destroy(rockMaterial);
            if(mainMesh!=null) Destroy(mainMesh);
            if(stoneMesh!=null) Destroy(stoneMesh);
            if(signMesh!=null) Destroy(signMesh);
            if(signMaterial!=null) Destroy(signMaterial);
        }
    }
}
#endif
