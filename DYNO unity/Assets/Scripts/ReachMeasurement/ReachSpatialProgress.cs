using System;
using UnityEngine;
using UnityEngine.UI;

// Presentation snapshots only. No input handlers, measurement timers, or completion decisions.
[Serializable] public sealed class ReachSpatialProgressState {
    public bool visible; public string stream=""; public long sequence; public double generatedAt;
    public string attempt="", state="preparing", instruction="", status="", tracking="unknown";
    public int stage; public float[] bars=new float[3]; public bool[] completed=new bool[3];
    public ReachUnityPlatformBridge.Point instructionAnchor, anchor, right, up, forward;
}
// Complete snapshots on the existing display channel; duplicates never extend freshness.
public sealed class ReachSpatialProgressInbox {
    ReachSpatialProgressState current;
    string stream;long sequence;double generation=double.NegativeInfinity;
    public const double MaximumAge=2;
    public static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000.0;
    public bool Receive(ReachSpatialProgressState data,double now) {
        if(data==null) {current=null;return false;}
        if(string.IsNullOrEmpty(data.stream)||data.sequence<1||!double.IsFinite(data.generatedAt)||data.generatedAt>now+.5||now-data.generatedAt>MaximumAge)return false;
        if(data.stream==stream ? data.sequence<=sequence : data.generatedAt<=generation)return false;
        if(data.stage<0||data.stage>2||data.bars==null||data.bars.Length!=3||data.completed==null||data.completed.Length!=3)return false;
        if(data.visible && (!Finite(data.instructionAnchor)||!Finite(data.anchor)||!Finite(data.right)||!Finite(data.up)||!Finite(data.forward)))return false;
        for(int i=0;i<3;i++)if(!float.IsFinite(data.bars[i])||data.bars[i]!=(data.completed[i]?1:0))return false;
        stream=data.stream;sequence=data.sequence;generation=data.generatedAt;current=data;return true;
    }
    static bool Finite(ReachUnityPlatformBridge.Point p) => p!=null&&float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    public ReachSpatialProgressState Current(double now) => current!=null&&now-current.generatedAt<=MaximumAge&&current.generatedAt<=now+.5?current:null;
}
[Serializable] public sealed class ReachSpatialProgressStyle {
    [Min(.1f)] public float width=.42f;
    [Min(.04f)] public float height=.075f;
    [Min(.1f)] public float instructionWidth=.42f;
    [Min(.1f)] public float instructionHeight=.14f;
    public Vector3 instructionOffset=Vector3.zero;
    public Vector3 offset=Vector3.zero; // metres in frozen head basis, on top of the native placement
    [Range(24,48)] public int instructionSize=30;
    [Range(14,24)] public int detailSize=17;
    public Color panel=new Color(.09f,.11f,.13f,.96f);
    public Color current=new Color(184/255f,1,0,1);
    public Color complete=new Color(.514f,.89f,.804f,1);
    public Color warning=new Color(1,.75f,.32f,1);
}
public sealed class ReachSpatialProgress : IDisposable {
    readonly ReachSpatialProgressStyle style; readonly Transform parent;
    GameObject root,instructionRoot; RectTransform rect,instructionRect; Text instruction,status,number; readonly Text[] labels=new Text[3];
    readonly Image[] tabs=new Image[3],fills=new Image[3]; Font font; Sprite rounded; Texture2D corners;
    public GameObject Root => root;
    public GameObject InstructionRoot => instructionRoot;
    public ReachSpatialProgress(Transform parent,ReachSpatialProgressStyle style) { this.parent=parent;this.style=style; }
    public void Apply(ReachSpatialProgressState data,Matrix4x4 anchor) {
        if(data==null || !data.visible || data.anchor==null || data.instructionAnchor==null) { Hide();return; }
        EnsureView(); if(root==null || instructionRoot==null)return;
        root.SetActive(true);instructionRoot.SetActive(true);
        Place(rect,data.anchor,style.offset,new Vector2(Mathf.Max(.1f,style.width)/500,Mathf.Max(.04f,style.height)/90),data,anchor);
        Place(instructionRect,data.instructionAnchor,style.instructionOffset,new Vector2(Mathf.Max(.1f,style.instructionWidth)/500,Mathf.Max(.1f,style.instructionHeight)/170),data,anchor);
        instruction.text=data.instruction;instruction.fontSize=style.instructionSize;
        instruction.resizeTextForBestFit=true;instruction.resizeTextMinSize=24;instruction.resizeTextMaxSize=Mathf.Max(24,style.instructionSize);
        status.text=(data.tracking=="lost" ? "! " : data.state=="paused" ? "II " : "• ")+data.status;status.fontSize=style.detailSize;status.color=data.tracking=="lost"?style.warning:data.tracking=="normal"?style.complete:Color.white;
        int completedCount=0;for(int i=0;i<3;i++)if(data.completed!=null&&i<data.completed.Length&&data.completed[i])completedCount++;
        number.text="실제 동작 완료 "+completedCount+"/3";
        for(int i=0;i<3;i++) {
            bool done=data.completed!=null&&i<data.completed.Length&&data.completed[i];
            bool current=i==data.stage;var color=done?style.complete:current?style.current:new Color(.5f,.54f,.6f,1);
            tabs[i].color=current?new Color(.25f,.29f,.20f,1):style.panel;
            labels[i].text=(i+1)+"/3 "+(done?"완료":current?"현재":"대기");labels[i].color=color;
            fills[i].color=color;fills[i].fillAmount=done?1:0;
        }
    }
    static void Place(RectTransform view,ReachUnityPlatformBridge.Point position,Vector3 offset,Vector2 scale,ReachSpatialProgressState data,Matrix4x4 anchor) {
        Vector3 right=Direction(data.right,Vector3.right),up=Direction(data.up,Vector3.up),forward=Direction(data.forward,Vector3.forward);
        view.position=anchor.MultiplyPoint3x4(Point(position)+right*offset.x+up*offset.y-forward*offset.z);
        view.rotation=anchor.rotation*Quaternion.LookRotation(forward,up);
        view.localScale=new Vector3(scale.x,scale.y,1);
    }
    static Vector3 Point(ReachUnityPlatformBridge.Point p) => new Vector3(p.x,p.y,-p.z);
    static Vector3 Direction(ReachUnityPlatformBridge.Point p,Vector3 fallback) {
        if(p==null)return fallback;var v=Point(p);return v.sqrMagnitude>.5f?v.normalized:fallback;
    }
    // Hide rather than cover any known ball/hand/trail point in front of the viewer.
    public void AvoidOccluding(Vector3 viewer,Vector3 point) {
        AvoidOccluding(rect,viewer,point,new Vector2(270,50));
        AvoidOccluding(instructionRect,viewer,point,new Vector2(270,90));
    }
    static void AvoidOccluding(RectTransform view,Vector3 viewer,Vector3 point,Vector2 halfSize) {
        if(view==null||!view.gameObject.activeSelf)return;
        var ray=new Ray(viewer,point-viewer);var plane=new Plane(view.forward,view.position);
        if(!plane.Raycast(ray,out float distance)||distance>Vector3.Distance(viewer,point))return;
        var local=view.InverseTransformPoint(ray.GetPoint(distance));
        if(Mathf.Abs(local.x)<halfSize.x&&Mathf.Abs(local.y)<halfSize.y)view.gameObject.SetActive(false);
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
        if(root!=null&&instructionRoot!=null)return;
        Dispose();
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
        rect=Node("Reach read-only measurement progress",parent,new Vector2(500,90),Vector2.zero);root=rect.gameObject;
        root.transform.SetParent(null,true);var canvas=root.AddComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.overrideSorting=false;
        Box("Completion panel",rect,new Vector2(500,90),Vector2.zero,style.panel);
        for(int i=0;i<3;i++) {
            float x=(i-1)*160;
            tabs[i]=Box("Folder "+(i+1),rect,new Vector2(156,53),new Vector2(x,4),style.panel);
            Box("Folder lip "+(i+1),tabs[i].transform,new Vector2(100,12),new Vector2(-23,25),style.panel);
            labels[i]=Label("Stage "+(i+1),tabs[i].transform,new Vector2(150,30),new Vector2(0,6),17);
            Box("Progress track",tabs[i].transform,new Vector2(128,5),new Vector2(0,-15),new Color(.25f,.28f,.32f,1));
            fills[i]=Box("Completed movement slot",tabs[i].transform,new Vector2(128,5),new Vector2(0,-15),style.current);
            fills[i].type=Image.Type.Filled;fills[i].fillMethod=Image.FillMethod.Horizontal;fills[i].fillOrigin=0;
        }
        number=Label("Completed count",rect,new Vector2(464,20),new Vector2(0,-32),14);
        instructionRect=Node("Reach fixed front instruction",parent,new Vector2(500,170),Vector2.zero);instructionRoot=instructionRect.gameObject;
        instructionRoot.transform.SetParent(null,true);var instructionCanvas=instructionRoot.AddComponent<Canvas>();instructionCanvas.renderMode=RenderMode.WorldSpace;
        Box("Fixed front panel",instructionRect,new Vector2(500,170),Vector2.zero,style.panel);
        var glow=Resources.Load<Texture2D>("ReachProgress/Glow");
        if(glow!=null) {var r=Node("Figma 690:1234 glow",instructionRect,new Vector2(500,91),new Vector2(0,-39.5f));var image=r.gameObject.AddComponent<RawImage>();image.texture=glow;image.color=new Color(1,1,1,.2f);image.raycastTarget=false;}
        instruction=Label("Primary instruction",instructionRect,new Vector2(464,84),new Vector2(0,25),style.instructionSize);
        status=Label("Tracking and pause",instructionRect,new Vector2(464,48),new Vector2(0,-47),style.detailSize);
    }
    public void Hide() {if(root!=null)root.SetActive(false);if(instructionRoot!=null)instructionRoot.SetActive(false);}
    public void Dispose() {
        Release(root);Release(instructionRoot);Release(rounded);Release(corners);root=null;instructionRoot=null;rect=null;instructionRect=null;
    }
    static void Release(UnityEngine.Object obj) { if(obj==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(obj);else UnityEngine.Object.DestroyImmediate(obj); }
}
