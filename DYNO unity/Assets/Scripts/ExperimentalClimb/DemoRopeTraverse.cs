#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // All interaction points use the same seated course frame as the original holds.
    public sealed class DemoRopeTraverse : MonoBehaviour
    {
        public enum Stage { Rest, Approach, Climb, Land, Main, FinishLanding, Finished }
        public Stage Phase { get; private set; }
        public bool Resting => Phase == Stage.Rest || Phase == Stage.Approach;
        public const int Knots = 6;
        public float Ascent => Climbed*Pitch + pulled;
        public const float Pitch = .20f;
        public int Climbed { get; private set; }
        public int LastHand { get; private set; } = -1;
        public Vector3 PanelCenter(int hand) => Left * new Vector3(hand == 0 ? -.105f : .105f,-.13f,.40f);
        public Vector3 ActiveKnot => transform.InverseTransformPoint(destination.TransformPoint(new Vector3(0,.02f + Pitch*Climbed,.92f)));
        static readonly Quaternion Left = Quaternion.Euler(0,-28,0);
        public ExperimentalClimbRun MainRun { get; private set; }
        Mesh mainMesh;
        Transform mainFrame;
        Transform scenery, destination;
        readonly Dictionary<Material,Material> ropeMaterials = new Dictionary<Material,Material>();
        public float DestinationOpacity { get; private set; }
        const float RevealSeconds = .8f;
        const float ApproachSeconds = 1.4f;
        Vector3 checkpoint, ropeBase, approachEnd, summitEnd, handAtGrab;
        GameObject panels;
        Material panelMaterial, rockMaterial;
        Mesh islandMesh;
        float travel, pulled;
        double sampleTime;
        int gripping = -1;
        public void Prepare(Transform moving, ClimbBackdropView wall, GameObject prefab)
        {
            scenery = moving;
            destination = new GameObject("Prepared rope and final island").transform;
            destination.SetParent(moving,false);
            destination.gameObject.SetActive(false);
            float deckY = .02f + Knots*Pitch;
            var island = new GameObject("Rope summit island");
            island.transform.SetParent(destination,false);
            islandMesh = ((FloatingDemoCourse)GetComponent<ExperimentalClimbRun>().Layout).BuildIslands(2f,true);
            island.transform.localScale = new Vector3(1.3f,.45f,.85f);
            island.transform.localPosition = new Vector3(0,deckY-.90f,.95f-FloatingDemoCourse.Depth*.85f);
            island.AddComponent<MeshFilter>().sharedMesh = islandMesh;
            rockMaterial = new Material(wall.GetComponent<MeshRenderer>().sharedMaterial);
            rockMaterial.SetFloat("_Reveal",1.1f); rockMaterial.SetFloat("_RevealTopY",4);
            rockMaterial.SetFloat("_Opacity",1); rockMaterial.SetFloat("_ZWrite",1); rockMaterial.renderQueue=2000;
            island.AddComponent<MeshRenderer>().sharedMaterial = rockMaterial;

            var tutorial = (FloatingDemoCourse)GetComponent<ExperimentalClimbRun>().Layout;
            var route = new FloatingDemoCourse(tutorial.LongReach,true);
            mainFrame = new GameObject("30m climbing course").transform;
            mainFrame.SetParent(destination,false);
            mainFrame.gameObject.SetActive(false);
            mainFrame.localPosition = new Vector3(0,deckY+1.15f,1.53f);
            var rocks = new GameObject("Climbable floating stones").transform;
            rocks.SetParent(mainFrame,false);
            mainMesh = route.BuildIslands(route[route.Count-1].position.y + .12f);
            rocks.gameObject.AddComponent<MeshFilter>().sharedMesh = mainMesh;
            rocks.gameObject.AddComponent<MeshRenderer>().sharedMaterial = rockMaterial;
            MainRun = mainFrame.gameObject.AddComponent<ExperimentalClimbRun>();
            MainRun.Initialize(prefab,rocks,route);
            for(int metres=10; metres<=30; metres+=10)
            {
                int index = Mathf.RoundToInt(metres / .30f);
                Vector3 point = route[index].position;
                // Attach alongside the grip on its stone, clear of the climbing line.
                float markY=route[0].position.y + metres;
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
            float y = .02f - Pitch*.5f;
            AddSegment("RopeBottom",y-.16f,.16f);
            for (int i=0;i<Knots;i++) AddSegment("RopeMiddle",y+i*Pitch,Pitch);
            AddSegment("RopeTop",y+Knots*Pitch,Pitch*.5f+.02f);
            SetDestinationOpacity(0);
            panels = new GameObject("Two palm departure panels");
            panels.SetActive(false);
            panels.transform.SetParent(transform,false);
            panelMaterial = new Material(Resources.Load<Shader>("MinimapCallout"));
            panelMaterial.mainTexture = Resources.Load<Texture2D>("DemoRope/PalmPanel");
            panelMaterial.color = new Color(1,1,1,.32f);
            for(int hand=0;hand<2;hand++)
            {
                var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(panel.GetComponent<Collider>());
                panel.transform.SetParent(panels.transform,false);
                panel.transform.localPosition = PanelCenter(hand);
                panel.transform.localRotation = Left;
                panel.transform.localScale = new Vector3(hand==0 ? .19f : -.19f,.20f,1);
                panel.GetComponent<Renderer>().sharedMaterial = panelMaterial;
            }
        }
        static void Sign(Transform parent, Vector3 point,string label,float width)
        {
            var board=GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(board.GetComponent<Collider>());
            board.name=label;
            board.transform.SetParent(parent,false);
            board.transform.localPosition=point;
            board.transform.localScale=new Vector3(width,.07f,.012f);
            var text=new GameObject("Sign lettering").AddComponent<TextMesh>();
            text.transform.SetParent(parent,false);
            text.transform.localPosition=point+Vector3.back*.008f;
            text.anchor=TextAnchor.MiddleCenter;
            text.alignment=TextAlignment.Center;
            text.fontSize=80;
            text.characterSize=.012f;
            text.color=Color.black;
            text.text=label;
            var bounds=text.GetComponent<Renderer>().localBounds;
            if(bounds.size.x>0 && bounds.size.y>0)
                text.transform.localScale=Vector3.one*Mathf.Min(width*.86f/bounds.size.x,.05f/bounds.size.y);
        }
        public void EnterRest()
        {
            checkpoint = scenery.localPosition;
            ropeBase = -checkpoint;
            destination.localPosition = ropeBase;
            approachEnd = checkpoint + Vector3.back*.52f;
            summitEnd = checkpoint - new Vector3(0,.02f+Knots*Pitch+1.15f,1.53f);
            var post=GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(post.GetComponent<Collider>());
            post.transform.SetParent(panels.transform,false);
            post.transform.localPosition=new Vector3(0,-.40f,.56f);
            post.transform.localScale=new Vector3(.025f,.30f,.023f);
            Sign(panels.transform,new Vector3(0,-.25f,.54f),"←",.18f);
            ReturnToCheckpoint();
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
        void AddSegment(string name,float bottom,float height)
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
            holder.localPosition=new Vector3(0,bottom,.92f)-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)*scale;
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
            if(Phase==Stage.Main || Phase==Stage.FinishLanding)
            {
                if(MainRun.IsCompleted) return;
                MainRun.Motor.ResumeFromLauncher(0);
                scenery.localPosition=summitEnd;
                return;
            }
            if(Phase==Stage.Climb || Phase==Stage.Land)
            {
                Climbed=0; pulled=0; LastHand=-1; ResetGrip();
                Phase=Stage.Climb; travel=0;
                scenery.localPosition=approachEnd;
                return;
            }
            approachEnd=checkpoint+Vector3.back*.52f;
            summitEnd=checkpoint-new Vector3(0,.02f+Knots*Pitch+1.15f,1.53f);
            scenery.localRotation=Quaternion.identity;
            destination.localRotation=Left;
            Phase=Stage.Rest; travel=0; Climbed=0; pulled=0; LastHand=-1; ResetGrip();
            SetDestinationOpacity(0); destination.gameObject.SetActive(false);
            scenery.localPosition=checkpoint; panels.SetActive(true);
        }
        public void ResetGrip() { gripping=-1; sampleTime=0; }
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now,float dt)
        {
            if(Phase==Stage.Main)
            {
                scenery.localPosition=summitEnd+Vector3.down*MainRun.Motor.Height;
                if(MainRun.IsCompleted) { Phase=Stage.FinishLanding; travel=0; }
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
                if(looking && TouchesPanel(left,0,now) && TouchesPanel(right,1,now))
                { destination.gameObject.SetActive(true); Phase=Stage.Approach; travel=0; }
                return;
            }
            if(Phase==Stage.Approach || Phase==Stage.Land)
            {
                bool approach=Phase==Stage.Approach;
                travel+=Mathf.Min(dt,.05f);
                float progress;
                if(approach)
                {
                    float alpha=Mathf.SmoothStep(0,1,Mathf.Clamp01(travel/RevealSeconds));
                    var turn=Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(Left),alpha);
                    scenery.localRotation=turn;
                    if(DestinationOpacity<1) SetDestinationOpacity(alpha);
                    panelMaterial.color=new Color(1,1,1,1-alpha);
                    if(alpha>=1 && panels.activeSelf) panels.SetActive(false);
                    progress=Mathf.Clamp01((travel-RevealSeconds)/ApproachSeconds);
                }
                else progress=Mathf.Clamp01(travel/1.8f);
                var start=approach?checkpoint:approachEnd+Vector3.down*(Knots*Pitch);
                scenery.localPosition=(approach ? scenery.localRotation*checkpoint : checkpoint) + Vector3.Lerp(start-checkpoint,(approach?approachEnd:summitEnd)-checkpoint,Mathf.SmoothStep(0,1,progress));
                if(progress>=1)
                {
                    if(approach)
                    {
                        Vector3 correction=scenery.localRotation*checkpoint-checkpoint;
                        approachEnd+=correction;
                        summitEnd+=correction;
                        Phase=Stage.Climb;
                    }
                    else
                    {
                        scenery.localPosition=summitEnd;
                        mainFrame.SetParent(transform,true);
                        mainFrame.localPosition=Vector3.zero;
                        mainFrame.localRotation=Quaternion.identity;
                        Phase=Stage.Main;
                        MainRun.SetPaused(false);
                    }
                }
                return;
            }
            if(Phase!=Stage.Climb) return;
            if(gripping<0)
            {
                for(int h=0;h<2;h++)
                {
                    var f=h==0?left:right;
                    if(h==LastHand || !Fresh(f,now) || Vector3.Distance(f.contact,ActiveKnot)>.085f) continue;
                    gripping=h; handAtGrab=f.wrist; sampleTime=f.sourceTime; break;
                }
                return;
            }
            var hand=gripping==0?left:right;
            if(!Fresh(hand,now) || Vector3.Distance(hand.contact,ActiveKnot)>.14f)
            { ResetGrip(); return; }
            if(hand.sourceTime<=sampleTime) return;
            double gap=hand.sourceTime-sampleTime;
            var delta=handAtGrab-hand.wrist;
            handAtGrab=hand.wrist; sampleTime=hand.sourceTime;
            if(gap>.12 || delta.magnitude>.15f || delta.magnitude/gap>2.5) { ResetGrip(); return; }
            pulled=Mathf.Clamp(pulled+delta.y,0,Pitch);
            scenery.localPosition=approachEnd+Vector3.down*(Climbed*Pitch+pulled);
            if(pulled<Pitch-.0001f) return;
            LastHand=gripping; ResetGrip(); Climbed++; pulled=0;
            if(Climbed==Knots) {Phase=Stage.Land; travel=0;}
        }
        void OnDestroy()
        {
            foreach(var material in ropeMaterials.Values) Destroy(material);
            if(panels!=null) Destroy(panels);
            if(panelMaterial!=null) Destroy(panelMaterial);
            if(rockMaterial!=null) Destroy(rockMaterial);
            if(mainMesh!=null) Destroy(mainMesh);
            if(islandMesh!=null) Destroy(islandMesh);
        }
    }
}
#endif
