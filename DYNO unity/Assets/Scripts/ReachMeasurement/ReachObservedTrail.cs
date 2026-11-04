using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One bounded mesh. All points are display-only copies of accepted observations.
public sealed class ReachObservedTrail : IDisposable {
    public const int MaximumSegments=1024;
    readonly Transform parent; readonly Material template;
    readonly List<Vector3> vertices=new List<Vector3>(); readonly List<int> triangles=new List<int>();
    GameObject view; Mesh mesh; Material material;
    float width=.002f; Color tint; float lastWidth; Color lastTint;
    object lastPoints, lastSegments; string lastKey; bool lastVisible;
    public int SegmentCount { get; private set; }
    public ReachObservedTrail(Transform parent, Material template) { this.parent=parent;this.template=template; }
    public void Apply(ReachUnityPlatformBridge.Display frame, Matrix4x4 anchor, float thickness=.002f, Color? color=null) {
        width=Mathf.Max(.0001f,thickness);tint=color ?? new Color(1f,1f,1f,.94f);
        if(string.IsNullOrEmpty(frame.trailKey)) { Dispose(); return; }
        if(ReferenceEquals(lastPoints,frame.trail) && lastKey==frame.trailKey && lastVisible==frame.showTrail && ReferenceEquals(lastSegments,frame.trailSegments) && width==lastWidth && tint==lastTint) return;
        lastSegments=frame.trailSegments;lastWidth=width;lastTint=tint;
        lastPoints=frame.trail;lastKey=frame.trailKey;lastVisible=frame.showTrail;
        vertices.Clear();triangles.Clear();SegmentCount=0;
        if(!frame.showTrail || frame.trail==null || frame.trailSegments==null || frame.trail.Length!=frame.trailSegments.Length) {
            if(mesh!=null) mesh.Clear(); if(view!=null) view.SetActive(false); return;
        }
        var points=frame.trail;var segments=frame.trailSegments;
        for (int i = 1; i < points.Length && SegmentCount < MaximumSegments; i++) {
            if (segments[i] != segments[i-1] || points[i] == null || points[i-1] == null) continue;
            var a = Convert(points[i-1], frame.demo, anchor);
            var b = Convert(points[i], frame.demo, anchor);
            float lengthSquared = (b-a).sqrMagnitude;
            if (float.IsFinite(lengthSquared) && lengthSquared > 1e-10f) AddSegment(a,b);
        }
        if(SegmentCount==0) { if(mesh!=null) mesh.Clear();if(view!=null)view.SetActive(false);return; }
        EnsureView(); material.color=tint; mesh.Clear();mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();view.SetActive(true);
    }
    static Vector3 Convert(ReachUnityPlatformBridge.Point point,bool demo,Matrix4x4 anchor) {
        var p=new Vector3(point.x,point.y,-point.z);return demo ? anchor.MultiplyPoint3x4(p) : p;
    }
    void AddSegment(Vector3 a,Vector3 b) {
        var d=(b-a).normalized;
        var u=Vector3.Cross(d,Mathf.Abs(d.y)<.9f ? Vector3.up : Vector3.right).normalized*(width*.5f);
        var v=Vector3.Cross(d,u).normalized*(width*.5f);
        AddQuad(a,b,u);AddQuad(a,b,v);SegmentCount++;
    }
    void AddQuad(Vector3 a,Vector3 b,Vector3 side) {
        int n=vertices.Count;vertices.Add(a-side);vertices.Add(a+side);vertices.Add(b+side);vertices.Add(b-side);
        triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);
    }
    void EnsureView() {
        if(view!=null) return;
        view=new GameObject("Reach observed hand trail");view.transform.SetParent(parent,false);
        // Vertices are world coordinates; do not apply the tracking origin twice.
        view.transform.SetParent(null,true);view.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);view.transform.localScale=Vector3.one;
        mesh=new Mesh { name="Reach continuous hand trail" };mesh.MarkDynamic();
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
        vertices.Clear();triangles.Clear();lastPoints=null;lastSegments=null;lastKey=null;lastVisible=false;SegmentCount=0;
    }
    static void Release(UnityEngine.Object value) { if(value==null)return; if(Application.isPlaying) UnityEngine.Object.Destroy(value);else UnityEngine.Object.DestroyImmediate(value); }
}
