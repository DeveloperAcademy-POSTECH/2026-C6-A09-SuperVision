using System;
using UnityEngine;
using UnityEngine.UI;

// Presentation snapshots only. No input handlers, measurement timers, or completion decisions.
[Serializable] public sealed class ReachSpatialProgressState {
    public bool visible;
    public string attempt="", state="preparing", instruction="", status="", tracking="unknown";
    public int stage; public float[] bars=new float[3]; public bool[] completed=new bool[3];
    public ReachUnityPlatformBridge.Point anchor, right, up, forward;
}
[Serializable] public sealed class ReachSpatialProgressStyle {
    [Min(.1f)] public float width=.42f;
    [Min(.1f)] public float height=.21f;
    public Vector3 offset=Vector3.zero; // metres in frozen head basis, on top of the native placement
    [Range(24,48)] public int instructionSize=30;
    [Range(14,24)] public int detailSize=17;
    public Color panel=new Color(.09f,.11f,.13f,.96f);
    public Color current=new Color(184/255f,1,0,1);
    public Color complete=new Color(.514f,.89f,.804f,1);
}
public sealed class ReachSpatialProgress : IDisposable {
    readonly ReachSpatialProgressStyle style; readonly Transform parent;
    GameObject root; RectTransform rect; Text instruction,status,number; readonly Text[] labels=new Text[3];
    readonly Image[] tabs=new Image[3],fills=new Image[3]; Font font; Sprite rounded; Texture2D corners;
    public GameObject Root => root;
    public ReachSpatialProgress(Transform parent,ReachSpatialProgressStyle style) { this.parent=parent;this.style=style; }
    public void Apply(ReachSpatialProgressState data,Matrix4x4 anchor) {
        if(data==null || !data.visible || data.anchor==null) { if(root!=null)root.SetActive(false);return; }
        EnsureView(); if(root==null)return;
        root.SetActive(true);
        Vector3 right=Direction(data.right,Vector3.right),up=Direction(data.up,Vector3.up),forward=Direction(data.forward,Vector3.forward);
        root.transform.position=anchor.MultiplyPoint3x4(Point(data.anchor)+right*style.offset.x+up*style.offset.y+forward*style.offset.z);
        root.transform.rotation=anchor.rotation*Quaternion.LookRotation(forward,up);
        root.transform.localScale=new Vector3(Mathf.Max(.1f,style.width)/500,Mathf.Max(.1f,style.height)/250,1);
        instruction.text=data.instruction;instruction.fontSize=style.instructionSize;
        status.text=(data.tracking=="lost" ? "! " : data.state=="paused" ? "II " : "• ")+data.status;status.fontSize=style.detailSize;
        number.text=(Mathf.Clamp(data.stage,0,2)+1)+"/3 · "+(data.state=="measuring"?"실제 손 관측 중":"측정 상태");
        for(int i=0;i<3;i++) {
            bool done=data.completed!=null&&i<data.completed.Length&&data.completed[i];
            bool current=i==data.stage;var color=done?style.complete:current?style.current:new Color(.5f,.54f,.6f,1);
            tabs[i].color=current?new Color(.25f,.29f,.20f,1):style.panel;
            labels[i].text=(i+1)+"/3 "+(done?"완료":current?"현재":"대기");labels[i].color=color;
            fills[i].color=color;fills[i].fillAmount=data.bars!=null&&i<data.bars.Length&&float.IsFinite(data.bars[i])?Mathf.Clamp01(data.bars[i]):0;
        }
    }
    static Vector3 Point(ReachUnityPlatformBridge.Point p) => new Vector3(p.x,p.y,-p.z);
    static Vector3 Direction(ReachUnityPlatformBridge.Point p,Vector3 fallback) {
        if(p==null)return fallback;var v=Point(p);return v.sqrMagnitude>.5f?v.normalized:fallback;
    }
    // Hide rather than cover any known ball/hand/trail point in front of the viewer.
    public void AvoidOccluding(Vector3 viewer,Vector3 point) {
        if(root==null||!root.activeSelf)return;
        var ray=new Ray(viewer,point-viewer);var plane=new Plane(root.transform.forward,root.transform.position);
        if(!plane.Raycast(ray,out float distance)||distance>Vector3.Distance(viewer,point))return;
        var local=rect.InverseTransformPoint(ray.GetPoint(distance));
        if(Mathf.Abs(local.x)<270&&Mathf.Abs(local.y)<145)root.SetActive(false);
    }
    RectTransform Node(string name,Transform owner,Vector2 size,Vector2 position) {
        var obj=new GameObject(name,typeof(RectTransform));obj.transform.SetParent(owner,false);
        var r=(RectTransform)obj.transform;r.sizeDelta=size;r.anchoredPosition=position;return r;
    }
    Image Box(string name,Transform owner,Vector2 size,Vector2 position,Color color) {
        var r=Node(name,owner,size,position);var image=r.gameObject.AddComponent<Image>();
        image.sprite=rounded;image.type=Image.Type.Sliced;image.color=color;image.raycastTarget=false;return image;
    }
    Text Label(string name,Transform owner,Vector2 size,Vector2 position,int fontSize) {
        var r=Node(name,owner,size,position);var text=r.gameObject.AddComponent<Text>();text.font=font;text.fontSize=fontSize;
        text.alignment=TextAnchor.MiddleCenter;text.color=Color.white;text.raycastTarget=false;text.supportRichText=false;
        text.horizontalOverflow=HorizontalWrapMode.Wrap;return text;
    }
    void EnsureView() {
        if(root!=null)return;
        font=Resources.Load<Font>("ReachProgress/NanumGothic-Regular");
        if(font==null) { Debug.LogError("[ReachProgress] Bundled Korean font missing");return; }
        // Native rounded shape for the fallback folder tabs, not a substituted Figma image.
        corners=new Texture2D(64,64,TextureFormat.RGBA32,false);corners.wrapMode=TextureWrapMode.Clamp;
        var pixels=new Color[4096];
        for(int y=0;y<64;y++)for(int x=0;x<64;x++) {
            var center=new Vector2(Mathf.Clamp(x,16,47),Mathf.Clamp(y,16,47));
            pixels[y*64+x]=new Color(1,1,1,Mathf.Clamp01(16.5f-Vector2.Distance(new Vector2(x,y),center)));
        }
        corners.SetPixels(pixels);corners.Apply();rounded=Sprite.Create(corners,new Rect(0,0,64,64),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(16,16,16,16));
        rect=Node("Reach read-only measurement progress",parent,new Vector2(500,250),Vector2.zero);root=rect.gameObject;
        root.transform.SetParent(null,true);var canvas=root.AddComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.overrideSorting=false;
        Box("Glass-inspired high contrast panel",rect,new Vector2(500,250),Vector2.zero,style.panel);
        var glow=Resources.Load<Texture2D>("ReachProgress/Glow");
        if(glow!=null) {var r=Node("Figma 690:1234 glow",rect,new Vector2(500,91),new Vector2(0,-79.5f));var image=r.gameObject.AddComponent<RawImage>();image.texture=glow;image.raycastTarget=false;}
        for(int i=0;i<3;i++) {
            float x=(i-1)*160;
            tabs[i]=Box("Folder "+(i+1),rect,new Vector2(156,53),new Vector2(x,100),style.panel);
            Box("Folder lip "+(i+1),tabs[i].transform,new Vector2(100,12),new Vector2(-23,25),style.panel);
            labels[i]=Label("Stage "+(i+1),tabs[i].transform,new Vector2(150,30),new Vector2(0,6),17);
            Box("Progress track",tabs[i].transform,new Vector2(128,5),new Vector2(0,-15),new Color(.25f,.28f,.32f,1));
            fills[i]=Box("Observed milestone progress",tabs[i].transform,new Vector2(128,5),new Vector2(0,-15),style.current);
            fills[i].type=Image.Type.Filled;fills[i].fillMethod=Image.FillMethod.Horizontal;fills[i].fillOrigin=0;
        }
        instruction=Label("Primary instruction",rect,new Vector2(464,84),new Vector2(0,17),style.instructionSize);
        number=Label("Current stage",rect,new Vector2(464,28),new Vector2(0,-39),17);
        status=Label("Tracking and pause",rect,new Vector2(464,48),new Vector2(0,-82),style.detailSize);
    }
    public void Dispose() {
        Release(root);Release(rounded);Release(corners);root=null;rect=null;
    }
    static void Release(UnityEngine.Object obj) { if(obj==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(obj);else UnityEngine.Object.DestroyImmediate(obj); }
}
