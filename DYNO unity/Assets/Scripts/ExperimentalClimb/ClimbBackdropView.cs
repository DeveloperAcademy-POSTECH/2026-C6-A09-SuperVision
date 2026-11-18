#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb
{
    // Presentation adapter: replace the style/assets without touching the climbing motor.
    public sealed class ClimbBackdropView : MonoBehaviour
    {
        public DemoTerrain Demo { get; set; }
        public WideHoldSurface SummitHold { get; private set; }
        public float FrontDepth { get; private set; }
        public bool IsVisible => face != null && face.enabled;
        public bool IsBuilt { get; private set; }
        public Vector3 SummitEdgeStart {get;private set;}
        public Vector3 SummitEdgeEnd {get;private set;}
        public Vector3 SummitLanding {get;private set;}
        SummitEdgeView chalk;
        public float SummitHeight { get; private set; }
        public float Opacity { get; private set; }
        public Vector3[] Mounts { get; private set; }
        public Mesh SurfaceMesh { get; private set; }
        /// <summary>Lower edge of the generated cliff, retained for environment anchoring.</summary>
        public Vector3[] BaseRim { get; private set; }
        /// <summary>Lowest authored cliff edge in the cliff's local coordinate frame.</summary>
        public Vector3 FloorReference { get; private set; }
        ClimbGroundStyle groundStyle;
        public float OutlineOpacity => outlineMaterial == null ? 0 : outlineMaterial.GetFloat("_Opacity");
        IClimbLayout layout;
        CliffStyle style;
        Material surfaceMaterial, outlineMaterial;
        MeshRenderer face;
        readonly List<Renderer> decorations = new List<Renderer>();
        readonly List<Material> summitRevealMaterials = new List<Material>();
        float lastSummitReveal = -1;
        float introHoldReveal = 1;
        public void SetIntroHoldReveal(float value) { introHoldReveal=Mathf.Clamp01(value); Apply(); }
        float reveal, requested;
        bool manualOpacity;
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float RC_DevelopmentCliffOpacity();
#endif
        public void Configure(ExperimentalClimbRun run, CliffStyle appearance, bool visible, ClimbGroundStyle ground = null)
        {
            style = appearance; groundStyle=ground??new ClimbGroundStyle(); requested = visible ? 1 : 0; Opacity = requested;
            StartCoroutine(BuildWhenReady(run));
        }
        IEnumerator BuildWhenReady(ExperimentalClimbRun run)
        {
            if (run == null) yield break;
            // The rock mesh follows the actual fitted hold footprints.  Those
            // contacts are created by ExperimentalClimbRun.Start after the
            // hidden hold visuals are activated, so never race that lifecycle.
            while (run != null && !run.VisualsFitted) yield return null;
            if (run == null) yield break;
            layout=run.Layout;
            if (layout == null) yield break;
            Mounts=new Vector3[run.Count];
            for(int i=0;i<Mounts.Length;i++) {
                var p=layout[i].position;
                Mounts[i]=new Vector3(p.x,p.y,layout.FacetFor(i).Depth(p.x,p.y));
            }
            var footprints=new RockMountFootprint[run.Count];
            for(int i=0;i<footprints.Length;i++) {
                var contact=run.Holds[i].GetComponent<OrientedHoldContact>();
                if(contact==null)throw new System.InvalidOperationException("Fitted hold contact missing");
                var bounds=contact.LocalBounds;Vector2 min=Vector2.positiveInfinity,max=Vector2.negativeInfinity;
                for(int corner=0;corner<4;corner++) {
                    var back=new Vector3((corner&1)==0?bounds.min.x:bounds.max.x,(corner&2)==0?bounds.min.y:bounds.max.y,bounds.max.z);
                    var p=transform.InverseTransformPoint(contact.transform.TransformPoint(back));
                    var xy=new Vector2(p.x,p.y);min=Vector2.Min(min,xy);max=Vector2.Max(max,xy);
                }
                footprints[i]=new RockMountFootprint((min+max)*.5f,(max-min)*.5f+Vector2.one*.005f);
            }
            // Reserve summit clearance before the reveal begins while retaining the fitted
            // hold footprints used by personalized terrain generation.
            float safeSummitHeight = layout.Bounds.max.y + Mathf.Max(style.summitRise, .45f);
            Build(layout,Mathf.Max(safeSummitHeight, run.MinimumSummitHeight),footprints);
        }
        void Build(IClimbLayout layout,float minimumSummitHeight,RockMountFootprint[] footprints)
        {
            var shader = Resources.Load<Shader>("CliffSurface");
            if (shader == null) throw new System.InvalidOperationException("Resources/CliffSurface shader missing");
            surfaceMaterial = new Material(shader); surfaceMaterial.SetColor("_BaseColor", style.rock);
            ApplyRockTexture(surfaceMaterial);
            surfaceMaterial.SetFloat("_Cull", 2);
            outlineMaterial = new Material(shader); outlineMaterial.SetColor("_BaseColor", style.outline);
            outlineMaterial.SetFloat("_Unlit", 1); outlineMaterial.SetFloat("_ZWrite", 0);
            outlineMaterial.renderQueue = 3100;
            SummitHeight=Mathf.Max(layout.Bounds.max.y+style.summitRise,minimumSummitHeight);
            surfaceMaterial.SetFloat("_RevealBottomY", layout.Bounds.min.y - style.bottomMargin);
            surfaceMaterial.SetFloat("_RevealTopY", SummitHeight);
            surfaceMaterial.SetFloat("_RevealFeather", .075f);
            outlineMaterial.SetFloat("_RevealBottomY", layout.Bounds.min.y - style.bottomMargin);
            outlineMaterial.SetFloat("_RevealTopY", SummitHeight);
            outlineMaterial.SetFloat("_RevealFeather", .075f);
            if (Demo == DemoTerrain.Islands)
            {
                var course = (FloatingDemoCourse)layout;
                surfaceMaterial.SetFloat("_TerrainColors",1);
                SurfaceMesh = course.BuildIslands(SummitHeight);
                BaseRim = System.Array.Empty<Vector3>();
                FloorReference = new Vector3(layout.Bounds.center.x,layout.Bounds.min.y-style.bottomMargin,FloatingDemoCourse.Depth);
                gameObject.AddComponent<MeshFilter>().sharedMesh = SurfaceMesh;
                face = gameObject.AddComponent<MeshRenderer>();
                face.sharedMaterial = surfaceMaterial;
                if (!course.MainCourse)
                {
                    var albedo = Resources.Load<Texture2D>("FloatingRocks/TutorialStone");
                    if (!albedo) throw new System.InvalidOperationException("Missing tutorial rock albedo");
                    surfaceMaterial.SetTexture("_BaseMap", albedo);
                    surfaceMaterial.SetFloat("_UseRockUV", 2f);
                    FloatingRockLibrary.ApplyTutorialTiling(face);
                }
                FrontDepth = SurfaceMesh.bounds.max.z;
                SummitLanding = new Vector3(0,SummitHeight,FloatingDemoCourse.Depth+.6f);
                FitSummitHold();
                BuildJumpHold();
                IsBuilt = true;
                Apply();
                return;
            }
            var geometry=NaturalCliffMesh.Build(layout,style,SummitHeight,footprints);
            SurfaceMesh=geometry.Mesh;
            BaseRim=geometry.BaseRim;
            var baseCenter=Vector3.zero;
            foreach(var point in BaseRim) baseCenter+=point;
            if(BaseRim.Length>0) baseCenter/=BaseRim.Length;
            else baseCenter=SurfaceMesh.bounds.center;
            // The forest Terrain and the generated cliff must share the very same ground
            // height. The old eye-clearance reference sat below this edge and left a visible
            // air gap beneath the cliff on device.
            FloorReference=new Vector3(baseCenter.x,layout.Bounds.min.y-style.bottomMargin,baseCenter.z);
            gameObject.AddComponent<MeshFilter>().sharedMesh=SurfaceMesh;
            face=gameObject.AddComponent<MeshRenderer>();face.sharedMaterial=surfaceMaterial;
            face.shadowCastingMode=ShadowCastingMode.Off;face.receiveShadows=false;
            Line("Cliff silhouette",geometry.Left,false);
            Line("Cliff silhouette",geometry.Right,false);
            Line("Summit rim",geometry.Rim,true);
            float back=layout.Bounds.max.z+style.summitDepth;
            FrontDepth = SurfaceMesh.bounds.max.z;
            if(style.decorations && style.summitRock != null) {
                var leftRock=geometry.Rim[0];var rightRock=geometry.Rim[1];
                AddRock(new Vector3(leftRock.x,leftRock.y,back-.4f),.28f,25);
                AddRock(new Vector3(rightRock.x,rightRock.y,back-.6f),.4f,-30);
            }
            var front=layout.Facets[layout.Facets.Count-1];
            float centerX=layout.Bounds.center.x;
            SummitEdgeStart=new Vector3(centerX-.3f,SummitHeight,front.Depth(centerX-.3f,SummitHeight));
            SummitEdgeEnd=new Vector3(centerX+.3f,SummitHeight,front.Depth(centerX+.3f,SummitHeight));
            SummitLanding=new Vector3(centerX,SummitHeight,Mathf.Min(back-.25f,Mathf.Max(SummitEdgeStart.z,SummitEdgeEnd.z)+.55f));
            chalk=new GameObject("Summit grip chalk — central 60cm").AddComponent<SummitEdgeView>();
            chalk.transform.SetParent(transform,false);chalk.Build(SummitEdgeStart,SummitEdgeEnd,front.Slope.y);
            if (Demo == DemoTerrain.Cliff)
            {
                SummitLanding = new Vector3(0,SummitHeight,FloatingDemoCourse.Depth+.6f);
                FitSummitHold();
            }
            IsBuilt=true;Apply();
        }

        public float JumpHoldHeight => TutorialHold==null ? FloatingDemoCourse.JumpDeck
            : transform.InverseTransformPoint(TutorialHold.FrontPoint(.5f)).y;
        public WideHoldSurface TutorialHold {get;private set;}
        Material gaugeMaterial;
        Transform gauge;
        BilateralHoldAudio chargeAudio;
        public void ShowCharge(SummitTopOut action, WideHoldSurface hold)
        {
            if(action==null || hold==null) {if(chargeAudio!=null)chargeAudio.Reset();}
            else {
                var next=hold.GetComponent<BilateralHoldAudio>()??hold.gameObject.AddComponent<BilateralHoldAudio>();
                if(chargeAudio!=next && chargeAudio!=null)chargeAudio.Reset();
                chargeAudio=next;
                int mask=(action.Grips.Held(0)>=0?1:0)|(action.Grips.Held(1)>=0?2:0);
                chargeAudio.Step(mask,Time.realtimeSinceStartupAsDouble,action.GaugeVisible,action.ChargeSeconds);
            }
            bool visible=action!=null && hold!=null && action.GaugeVisible;
            // Main stages have only the summit bar; its gauge must not depend
            // on construction of the tutorial's separate jump hold.
            if(visible) EnsureChargeGauge();
            if(gauge==null) return;
            if(gauge.gameObject.activeSelf!=visible) gauge.gameObject.SetActive(visible);
            if(!visible) return;
            gauge.position=hold.transform.position+transform.up*.115f-transform.forward*.025f;
            gaugeMaterial.SetFloat("_Charge",action.ChargeSeconds);
        }
        void BuildJumpHold(float faceDepth=FloatingDemoCourse.Depth)
        {
            FloorReference=new Vector3(0,-1.15f,FloatingDemoCourse.Depth);
            TutorialHold=FitLongHold(FloatingDemoCourse.JumpDeck,faceDepth);
        }
        void EnsureChargeGauge()
        {
            if(gauge!=null) return;
            gauge=GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
            Destroy(gauge.GetComponent<Collider>());
            gauge.SetParent(transform,false);
            gauge.localScale=Vector3.one*.145f;
            gaugeMaterial=new Material(Resources.Load<Shader>("JumpCharge"));
            gauge.GetComponent<MeshRenderer>().sharedMaterial=gaugeMaterial;
            gauge.gameObject.SetActive(false);
        }
        public void BuildStageHolds(FloatingDemoCourse route,float deck)
        {
            style=new CliffStyle();
            Demo=DemoTerrain.Islands;
            SummitHeight=deck;
            var end=route[route.Count-1].position;
            float shiftX = route.TranslationFor(route.Count - 1).x;
            SummitLanding=new Vector3(shiftX,deck,end.z+.52f);
            SummitHold=FitLongHold(deck,end.z);
            SummitHold.transform.localPosition += Vector3.right * shiftX;
            SummitEdgeStart=transform.InverseTransformPoint(SummitHold.FrontPoint(0));
            SummitEdgeEnd=transform.InverseTransformPoint(SummitHold.FrontPoint(1));
            IsBuilt=true;
        }
        void FitSummitHold()
        {
            SummitHold=FitLongHold(SummitHeight,FloatingDemoCourse.Depth);
            SummitEdgeStart = transform.InverseTransformPoint(SummitHold.FrontPoint(0));
            SummitEdgeEnd = transform.InverseTransformPoint(SummitHold.FrontPoint(1));
        }
        WideHoldSurface FitLongHold(float deck,float faceDepth)
        {
            var holder = new GameObject("Summit long hold 87").transform;
            var prefab = Resources.Load<GameObject>("WideHoldModels/Holds05");
            var model = Instantiate(prefab,holder,false);
            // Holds05 has a flat -Z back and a sculpted +Z face in imported mesh space.
            model.transform.localRotation = Quaternion.Euler(0,180,0);
            var holdColor = new MaterialPropertyBlock();
            holdColor.SetColor("_BaseColor", FloatingDemoCourse.HoldLime);
            holdColor.SetColor("_Color", FloatingDemoCourse.HoldLime);
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null) continue;
                    var original = slots[i];
                    var fade = new Material(Resources.Load<Shader>("DemoRopeFade"));
                    fade.color = original.color;
                    fade.mainTexture = original.mainTexture;
                    slots[i] = fade;
                    summitRevealMaterials.Add(fade);
                    var name = original.name.ToLowerInvariant();
                    if (!name.Contains("bolt") && !name.Contains("metal"))
                        renderer.SetPropertyBlock(holdColor, i);
                }
                renderer.sharedMaterials = slots;
            }
            var contact = holder.gameObject.AddComponent<OrientedHoldContact>();
            contact.Fit();
            holder.SetParent(transform,false);
            var bounds = contact.LocalBounds;
            float scale = SummitTopOut.Width / bounds.size.x;
            holder.localScale = Vector3.one * scale;
            holder.localPosition = new Vector3(0,deck-.02f,faceDepth+style.mountOverlap)
                - new Vector3(bounds.center.x,bounds.max.y,bounds.max.z) * scale;
            var surface=holder.gameObject.AddComponent<WideHoldSurface>();
            surface.Initialize(contact);
            return surface;
        }
        void ApplyRockTexture(Material material)
        {
            // The generated mesh intentionally has no authored UVs. Object-space triplanar projection
            // keeps colour and relief attached to the moving rock without authored UV seams.
            var albedo = style.albedoTexture != null ? style.albedoTexture : Resources.Load<Texture2D>("CliffTextures/grey_plaster_diff_2k");
            var normal = style.normalTexture != null ? style.normalTexture : Resources.Load<Texture2D>("CliffTextures/grey_plaster_nor_gl_2k");
            if (albedo != null) material.SetTexture("_BaseMap", albedo);
            if (normal != null) material.SetTexture("_NormalMap", normal);
            material.SetFloat("_TextureTiling", style.textureTiling);
            material.SetFloat("_TextureBlendSharpness", style.textureBlendSharpness);
            material.SetFloat("_NormalStrength", style.normalStrength);
        }
        public float DepthAt(float x,float y)
        {
            for(int i=0;i<layout.Facets.Count;i++) {
                var facet=layout.Facets[i];
                if(y<=facet.Top || i==layout.Facets.Count-1)return facet.Depth(x,y);
                var next=layout.Facets[i+1];
                if(y<next.Bottom)return Mathf.Lerp(facet.Depth(x,y),next.Depth(x,y),Mathf.InverseLerp(facet.Top,next.Bottom,y));
            }
            return 0;
        }
        void Line(string name, Vector3[] points, bool loop)
        {
            if(points.Length<2)return;
            var obj=new GameObject(name);obj.transform.SetParent(transform,false);
            var line=obj.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=loop;
            for(int i=0;i<points.Length;i++)points[i]+=Vector3.back*.003f;
            line.positionCount=points.Length;line.SetPositions(points);line.widthMultiplier=style.outlineWidth;
            line.sharedMaterial=outlineMaterial;line.numCornerVertices=2;line.shadowCastingMode=ShadowCastingMode.Off;
        }
        void AddRock(Vector3 position,float size,float yaw)
        {
            var obj=Instantiate(style.summitRock,transform);obj.name="Replaceable summit rock";
            obj.transform.localPosition=position;obj.transform.localRotation=Quaternion.Euler(0,yaw,0);
            var filters=obj.GetComponentsInChildren<MeshFilter>();Bounds bounds=default;bool found=false;
            foreach(var f in filters) if(f.sharedMesh!=null) { if(!found){bounds=f.sharedMesh.bounds;found=true;}else bounds.Encapsulate(f.sharedMesh.bounds); }
            if(found)obj.transform.localScale=Vector3.one*(size/Mathf.Max(.001f,bounds.size.magnitude));
            foreach(var r in obj.GetComponentsInChildren<Renderer>()) { r.sharedMaterial=surfaceMaterial; r.shadowCastingMode=ShadowCastingMode.Off;decorations.Add(r); }
            foreach(var c in obj.GetComponentsInChildren<Collider>())Destroy(c);
        }
        public void SetReveal(float value){reveal=Mathf.Clamp01(value);Apply();}
        public void SetOpacity(float value,bool immediate=false){manualOpacity=true;requested=Mathf.Clamp01(value);if(immediate){Opacity=requested;Apply();}}
        public void SetVisible(bool value)=>SetOpacity(value?1:0,true);
        void Update()
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            if(!manualOpacity)requested=RC_DevelopmentCliffOpacity();
#endif
            if (Demo != DemoTerrain.None) requested = Demo == DemoTerrain.Islands ? 1 : 0;
            Opacity=Mathf.MoveTowards(Opacity,requested,Time.unscaledDeltaTime/.25f);Apply();
        }
        public void SetLongHoldReveal(float alpha)
        {
            if(SummitHold==null || Mathf.Approximately(alpha,lastSummitReveal)) return;
            SummitHold.gameObject.SetActive(alpha>.001f);
            if(TutorialHold!=null) TutorialHold.gameObject.SetActive(alpha>.001f);
            foreach(var material in summitRevealMaterials)
            {
                bool solid=alpha>=1;
                material.SetFloat("_Opacity",alpha);
                material.SetFloat("_ZWrite",solid ? 1 : 0);
                material.renderQueue=solid ? 2000 : 3000;
            }
            lastSummitReveal=alpha;
        }
        void Apply()
        {
            if(surfaceMaterial==null)return;
            chalk?.SetReveal(reveal);
            SetLongHoldReveal(Mathf.Min(reveal,introHoldReveal));
            surfaceMaterial.SetFloat("_Reveal",Demo == DemoTerrain.Islands ? 1.1f : reveal);
            surfaceMaterial.SetFloat("_Opacity",Demo == DemoTerrain.Islands ? reveal*Opacity : Opacity);
            // Until the reveal finishes this must remain genuinely transparent. Writing
            // depth while invisible would cut a black hole into the mixed-space view.
            bool opaque = Opacity >= .999f && reveal >= .995f;
            surfaceMaterial.SetFloat("_ZWrite",opaque ? 1 : 0);surfaceMaterial.renderQueue=opaque ? 2000 : 3000;
            face.enabled=Opacity>.001f && reveal>.001f;
            // Summit props have unrelated local coordinates; show them only once the
            // height-based cliff sweep has reached its final edge.
            foreach(var r in decorations)r.enabled=face.enabled && reveal >= .995f;
            // Keep the same thin contour at 0–50%, fade it out towards full immersion.
            outlineMaterial.SetFloat("_Opacity",Mathf.Min(1,(1-Opacity)*2)*.65f*reveal);
        }
        void OnDestroy(){if(gaugeMaterial!=null)Destroy(gaugeMaterial);foreach(var mat in summitRevealMaterials) Destroy(mat);if(SurfaceMesh!=null)Destroy(SurfaceMesh);if(surfaceMaterial!=null)Destroy(surfaceMaterial);if(outlineMaterial!=null)Destroy(outlineMaterial);}
    }
}
#endif
