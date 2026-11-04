using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One bounded mesh. All points are display-only copies of accepted observations.
public sealed class ReachDottedTrail : IDisposable {
    public const int MaximumDashes=2048;
    readonly Transform parent; readonly Material template;
    readonly List<Vector3> vertices=new List<Vector3>(); readonly List<int> triangles=new List<int>();
    GameObject view; Mesh mesh; Material material;
    float width=.002f; Color tint; Vector4 lastStyle; Color lastTint;
    object lastPoints; string lastKey; bool lastVisible;
    public int DashCount { get; private set; }
    public ReachDottedTrail(Transform parent, Material template) { this.parent=parent;this.template=template; }
    public void Apply(ReachUnityPlatformBridge.Display frame, Matrix4x4 anchor, float spacing=.022f, float dashFraction=.5f, float thickness=.002f, Color? color=null) {
        width=Mathf.Max(.0001f,thickness);tint=color ?? new Color(.12f,.5f,1f,.45f);
        if(string.IsNullOrEmpty(frame.trailKey)) { Dispose(); return; }
        var style=new Vector4(spacing,dashFraction,thickness,0);
        if(ReferenceEquals(lastPoints,frame.trail) && lastKey==frame.trailKey && lastVisible==frame.showTrail && style==lastStyle && tint==lastTint) return;
        lastStyle=style;lastTint=tint;
        lastPoints=frame.trail;lastKey=frame.trailKey;lastVisible=frame.showTrail;
        vertices.Clear();triangles.Clear();DashCount=0;
        if(!frame.showTrail || frame.trail==null || frame.trailSegments==null || frame.trail.Length!=frame.trailSegments.Length) {
            if(mesh!=null) mesh.Clear(); if(view!=null) view.SetActive(false); return;
        }
        var points=frame.trail;var segments=frame.trailSegments;
        float length=0;
        for(int i=1;i<points.Length;i++) if(segments[i]==segments[i-1] && points[i]!=null && points[i-1]!=null)
            length+=Vector3.Distance(Convert(points[i-1],frame.demo,anchor),Convert(points[i],frame.demo,anchor));
        float period=Mathf.Max(Mathf.Max(.001f,spacing),length/Mathf.Max(1,MaximumDashes-points.Length-1));
        float dash=period*Mathf.Clamp(dashFraction,.05f,.95f),along=0;
        for(int i=1;i<points.Length;i++) {
            if(segments[i]!=segments[i-1] || points[i]==null || points[i-1]==null) { along=0;continue; }
            var a=Convert(points[i-1],frame.demo,anchor);var b=Convert(points[i],frame.demo,anchor);
            var delta=b-a;float distance=delta.magnitude;
            if(!float.IsFinite(distance) || distance<.00001f) continue;
            var direction=delta/distance;
            // Integer dash slots avoid a float-epsilon loop stalling on very long paths.
            int first=Mathf.FloorToInt(along/period),last=Mathf.FloorToInt((along+distance)/period);
            for(int slot=first;slot<=last && DashCount<MaximumDashes;slot++) {
                float begin=Mathf.Max(along,slot*period),end=Mathf.Min(along+distance,slot*period+dash);
                if(end-begin>.00001f) AddDash(a+direction*(begin-along),a+direction*(end-along));
            }
            along+=distance;
        }
        if(DashCount==0) { if(mesh!=null) mesh.Clear();if(view!=null)view.SetActive(false);return; }
        EnsureView(); material.color=tint; mesh.Clear();mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();view.SetActive(true);
    }
    static Vector3 Convert(ReachUnityPlatformBridge.Point point,bool demo,Matrix4x4 anchor) {
        var p=new Vector3(point.x,point.y,-point.z);return demo ? anchor.MultiplyPoint3x4(p) : p;
    }
    void AddDash(Vector3 a,Vector3 b) {
        var d=(b-a).normalized;
        var u=Vector3.Cross(d,Mathf.Abs(d.y)<.9f ? Vector3.up : Vector3.right).normalized*(width*.5f);
        var v=Vector3.Cross(d,u).normalized*(width*.5f);
        AddQuad(a,b,u);AddQuad(a,b,v);DashCount++;
    }
    void AddQuad(Vector3 a,Vector3 b,Vector3 side) {
        int n=vertices.Count;vertices.Add(a-side);vertices.Add(a+side);vertices.Add(b+side);vertices.Add(b-side);
        triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);
    }
    void EnsureView() {
        if(view!=null) return;
        view=new GameObject("Reach observed dashed trail");view.transform.SetParent(parent,false);
        // Vertices are world coordinates; do not apply the tracking origin twice.
        view.transform.SetParent(null,true);view.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);view.transform.localScale=Vector3.one;
        mesh=new Mesh { name="Reach bounded dashed mesh" };mesh.MarkDynamic();
        view.AddComponent<MeshFilter>().sharedMesh=mesh;
        material=new Material(template);material.color=tint;
        material.SetFloat("_Surface",1);material.SetFloat("_ZWrite",1);material.SetFloat("_Cull",0);
        material.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);material.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.SetOverrideTag("RenderType","Transparent");material.renderQueue=3000;
        var renderer=view.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
    }
    public void Dispose() {
        if(view!=null) view.SetActive(false);
        Release(view);Release(mesh);Release(material);view=null;mesh=null;material=null;
        vertices.Clear();triangles.Clear();lastPoints=null;lastKey=null;lastVisible=false;DashCount=0;
    }
    static void Release(UnityEngine.Object value) { if(value==null)return; if(Application.isPlaying) UnityEngine.Object.Destroy(value);else UnityEngine.Object.DestroyImmediate(value); }
}
