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
        public float FrontDepth { get; private set; }
        public bool IsVisible => face != null && face.enabled;
        public bool IsBuilt { get; private set; }
        public Vector3 SummitEdgeStart {get;private set;}
        public Vector3 SummitEdgeEnd {get;private set;}
        public Vector3 SummitLanding {get;private set;}
        SummitEdgeView chalk;
        public float SummitHeight { get; private set; }
        public float Opacity { get; private set; } = 1;
        public Vector3[] Mounts { get; private set; }
        public Mesh SurfaceMesh { get; private set; }
        public float OutlineOpacity => outlineMaterial == null ? 0 : outlineMaterial.GetFloat("_Opacity");
        SeededClimbLayout layout;
        CliffStyle style;
        Material surfaceMaterial, outlineMaterial;
        MeshRenderer face;
        readonly List<Renderer> decorations = new List<Renderer>();
        float reveal, requested = 1;
        bool manualOpacity;
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float RC_DevelopmentCliffOpacity();
#endif
        public void Configure(ExperimentalClimbRun run, CliffStyle appearance, bool visible)
        {
            style = appearance; requested = visible ? 1 : 0; Opacity = requested;
            StartCoroutine(BuildWhenReady(run));
        }
        IEnumerator BuildWhenReady(ExperimentalClimbRun run)
        {
            while (run != null && !run.VisualsFitted) yield return null;
            if (run == null) yield break;
            layout=run.Layout;
            Mounts=new Vector3[run.Count];
            for(int i=0;i<Mounts.Length;i++) {
                var p=layout[i].position;
                Mounts[i]=new Vector3(p.x,p.y,layout.FacetFor(i).Depth(p.x,p.y));
            }
            Build(run.Layout,run.MinimumSummitHeight);
        }
        void Build(SeededClimbLayout layout,float minimumSummitHeight)
        {
            var shader = Resources.Load<Shader>("CliffSurface");
            if (shader == null) throw new System.InvalidOperationException("Resources/CliffSurface shader missing");
            surfaceMaterial = new Material(shader); surfaceMaterial.SetColor("_BaseColor", style.rock);
            ApplyRockTexture(surfaceMaterial);
            surfaceMaterial.SetFloat("_Cull", 2);
            outlineMaterial = new Material(shader); outlineMaterial.SetColor("_BaseColor", style.outline);
            outlineMaterial.SetFloat("_Unlit", 1); outlineMaterial.SetFloat("_ZWrite", 0);
            outlineMaterial.renderQueue = 3100;
            float left=layout.Bounds.min.x-style.sideMargin,right=layout.Bounds.max.x+style.sideMargin;
            SummitHeight=Mathf.Max(layout.Bounds.max.y+style.summitRise,minimumSummitHeight);
            var y=new List<float>();
            var rowFacets=new List<CliffFacet>();
            foreach(var facet in layout.Facets) {
                y.Add(facet.First==0?layout.Bounds.min.y-style.bottomMargin:facet.Bottom);rowFacets.Add(facet);
                y.Add(facet.First+facet.Count==layout.Count?SummitHeight:facet.Top);rowFacets.Add(facet);
            }
            // A closed cross-section: back, outer ridge, shoulder, climbing face, mirrored right.
            // Broad height-based waves keep adjacent facet rows coherent, including narrow bridges.
            const int columns=8;
            float back = layout.Bounds.max.z + style.summitDepth;
            var grid=new Vector3[y.Count,columns];
            float phase=(layout.Seed%997)*.013f;
            for(int row=0;row<y.Count;row++) {
                var facet=rowFacets[row];float height=y[row];
                float Wave(float offset)=>Mathf.Sin(height*1.35f+phase+offset)*.7f+Mathf.Sin(height*2.7f+offset)*.3f;
                float innerLeft=layout.Bounds.min.x-.16f-.05f*(1+Wave(.4f));
                float innerRight=layout.Bounds.max.x+.16f+.05f*(1+Wave(2.1f));
                float outerLeft=Mathf.Min(left+style.edgeVariation*Wave(0),innerLeft-.22f);
                float outerRight=Mathf.Max(right+style.edgeVariation*Wave(2.7f),innerRight+.22f);
                float shoulderLeft=Mathf.Lerp(innerLeft,outerLeft,.52f);
                float shoulderRight=Mathf.Lerp(innerRight,outerRight,.52f);
                // Outer ridges do not inherit discontinuities between climbing planes.
                // This matters especially when the solid faces are hidden.
                float depthLeft=layout.Bounds.center.z+style.sideTurnDepth+.08f*Wave(.8f);
                float depthRight=layout.Bounds.center.z+style.sideTurnDepth+.08f*Wave(3.4f);
                grid[row,1]=new Vector3(outerLeft,height,depthLeft);
                grid[row,3]=new Vector3(innerLeft,height,facet.Depth(innerLeft,height));
                grid[row,4]=new Vector3(innerRight,height,facet.Depth(innerRight,height));
                grid[row,6]=new Vector3(outerRight,height,depthRight);
                grid[row,2]=new Vector3(shoulderLeft,height,Mathf.Lerp(grid[row,3].z,depthLeft,.28f));
                grid[row,5]=new Vector3(shoulderRight,height,Mathf.Lerp(grid[row,4].z,depthRight,.28f));
                grid[row,0]=new Vector3(outerLeft+.16f,height,back);
                grid[row,7]=new Vector3(outerRight-.16f,height,back);
            }
            var vertices = new List<Vector3>();
            void Tri(Vector3 a, Vector3 b, Vector3 c) { vertices.Add(a);vertices.Add(b);vertices.Add(c); }
            for(int row=0;row<y.Count-1;row++) for(int col=0;col<columns;col++) {
                int next=(col+1)%columns;
                var a=grid[row,col];var b=grid[row+1,col];var c=grid[row+1,next];var d=grid[row,next];
                Tri(a,b,c);Tri(a,c,d);
            }
            // Caps reuse the side vertices exactly; the summit stays horizontal to its irregular rim.
            int top=y.Count-1;
            foreach(int row in new[]{0,top}) {
                var center=new Vector3((grid[row,0].x+grid[row,7].x)*.5f,y[row],
                    (back+Mathf.Max(grid[row,3].z,grid[row,4].z))*.5f);
                for(int col=0;col<columns;col++) {
                    int next=(col+1)%columns;
                    if(row==top)Tri(center,grid[row,next],grid[row,col]);
                    else Tri(center,grid[row,col],grid[row,next]);
                }
            }
            SurfaceMesh = new Mesh { name="Generated cliff and summit" };
            if(vertices.Count > 65535) SurfaceMesh.indexFormat = IndexFormat.UInt32;
            SurfaceMesh.SetVertices(vertices);var indices = new int[vertices.Count];for(int i=0;i<indices.Length;i++)indices[i]=i;
            SurfaceMesh.SetTriangles(indices,0);SurfaceMesh.RecalculateNormals();SurfaceMesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = SurfaceMesh;
            face = gameObject.AddComponent<MeshRenderer>();face.sharedMaterial = surfaceMaterial;
            face.shadowCastingMode = ShadowCastingMode.Off; face.receiveShadows = false;
            // Only visible-side ridges: no rear wire cage or grid of every triangulated face.
            foreach(int col in new[]{1,3,4,6}) {
                var ridge=new Vector3[y.Count];
                for(int row=0;row<y.Count;row++)ridge[row]=grid[row,col];
                Line(col==1||col==6?"Cliff silhouette":"Cliff fold",ridge,false);
            }
            var rim=new Vector3[columns];
            for(int col=0;col<columns;col++)rim[col]=grid[top,col];
            Line("Summit rim",rim,true);
            // Sparse, alternating seams end within a large face instead of boxing in every group.
            for(int row=1;row<top;row+=4) {
                bool fromLeft=(row/4)%2==0;
                var start=grid[row,fromLeft?3:4];var end=grid[row,fromLeft?4:3];
                Line("Rock seam",new[]{start,Vector3.Lerp(start,end,.42f)},false);
            }
            FrontDepth = SurfaceMesh.bounds.max.z;
            if(style.decorations && style.summitRock != null) {
                AddRock(new Vector3(grid[top,0].x+.18f, SummitHeight,back-.4f), .28f, 25);
                AddRock(new Vector3(grid[top,7].x-.22f,SummitHeight,back-.6f), .4f, -30);
            }
            var front=layout.Facets[layout.Facets.Count-1];
            float centerX=layout.Bounds.center.x;
            SummitEdgeStart=new Vector3(centerX-.3f,SummitHeight,front.Depth(centerX-.3f,SummitHeight));
            SummitEdgeEnd=new Vector3(centerX+.3f,SummitHeight,front.Depth(centerX+.3f,SummitHeight));
            SummitLanding=new Vector3(centerX,SummitHeight,Mathf.Min(back-.25f,Mathf.Max(SummitEdgeStart.z,SummitEdgeEnd.z)+.55f));
            chalk=new GameObject("Summit grip chalk — central 60cm").AddComponent<SummitEdgeView>();
            chalk.transform.SetParent(transform,false);chalk.Build(SummitEdgeStart,SummitEdgeEnd,front.Slope.y);
            IsBuilt=true;Apply();
        }
        void ApplyRockTexture(Material material)
        {
            // The generated mesh intentionally has no authored UVs. World-space triplanar projection
            // keeps the material continuous while individual hold facets change angle and depth.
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
            Opacity=Mathf.MoveTowards(Opacity,requested,Time.unscaledDeltaTime/.25f);Apply();
        }
        void Apply()
        {
            if(surfaceMaterial==null)return;
            chalk?.SetReveal(reveal);
            surfaceMaterial.SetFloat("_Reveal",reveal);surfaceMaterial.SetFloat("_Opacity",Opacity);
            surfaceMaterial.SetFloat("_ZWrite",Opacity>=.999f?1:0);surfaceMaterial.renderQueue=Opacity>=.999f?2000:3000;
            face.enabled=Opacity>.001f && reveal>.001f;
            foreach(var r in decorations)r.enabled=face.enabled;
            // Keep the same thin contour at 0–50%, fade it out towards full immersion.
            outlineMaterial.SetFloat("_Opacity",Mathf.Min(1,(1-Opacity)*2)*.65f*reveal);
        }
        void OnDestroy(){if(SurfaceMesh!=null)Destroy(SurfaceMesh);if(surfaceMaterial!=null)Destroy(surfaceMaterial);if(outlineMaterial!=null)Destroy(outlineMaterial);}
    }
}
#endif
