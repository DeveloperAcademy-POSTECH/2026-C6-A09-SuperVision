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
    [Min(.1f)] public float instructionHeight=.21f;
    [Min(.1f)] public float ballInstructionLift=.23f;
    public Vector3 instructionOffset=Vector3.zero;
    public Vector3 offset=Vector3.zero; // metres in frozen head basis, on top of the native placement
    [Range(24,48)] public int instructionSize=24;
    [Range(14,24)] public int detailSize=17;
    public Color panel=new Color(128/255f,128/255f,128/255f,.3f);
    public Color current=new Color(184/255f,1,0,1);
    public Color complete=new Color(.514f,.89f,.804f,1);
    public Color warning=new Color(1,.75f,.32f,1);
}
// Figma 690:1173 / 690:1245: one 500x250 glass-like instruction panel.
// No folder tabs, completion bars, extra status panel, or measurement decisions.
public sealed class ReachSpatialProgress : IDisposable {
    readonly ReachSpatialProgressStyle style; readonly Transform parent;
    GameObject root; RectTransform rect; Text instruction,stage;
    Image background; RawImage glow; Font font; Sprite rounded,borderSprite; Texture2D corners,borderTexture;
    // Preserve callers' lifetime accessors; both refer to the same sole panel.
    public GameObject Root => root;
    public GameObject InstructionRoot => root;
    public ReachSpatialProgress(Transform parent,ReachSpatialProgressStyle style) { this.parent=parent;this.style=style; }
    public void Apply(ReachSpatialProgressState data,Matrix4x4 anchor) {
        if(data==null || !data.visible || data.anchor==null || data.instructionAnchor==null) { Hide();return; }
        EnsureView();if(root==null)return;
        root.SetActive(true);
        Place(data.instructionAnchor,style.instructionOffset,data,anchor);
        instruction.text=data.instruction;instruction.fontSize=style.instructionSize*3;
        instruction.resizeTextForBestFit=true;instruction.resizeTextMinSize=60;instruction.resizeTextMaxSize=Mathf.Max(20,style.instructionSize)*3;
        stage.text="<color=#B8FF00>"+(data.stage+1)+"</color><color=#FFFFFF80>/3</color>";
        // Original preparation glow asset. The moving-measurement frame has no glow.
        if(glow!=null)glow.gameObject.SetActive(data.state=="preparing"||data.state=="startRecognized");
    }
    public void PresentAboveBall(ReachSpatialProgressState data, ReachUnityPlatformBridge.Point ball, Matrix4x4 anchor) {
        if(data==null || !data.visible || root==null) { Hide();return; }
        root.SetActive(true);
        Place(ball??data.anchor,ball!=null?new Vector3(0,style.ballInstructionLift,0):Vector3.zero,data,anchor);
    }
    void Place(ReachUnityPlatformBridge.Point position,Vector3 offset,ReachSpatialProgressState data,Matrix4x4 anchor) {
        Vector3 right=Direction(data.right,Vector3.right),up=Direction(data.up,Vector3.up),forward=Direction(data.forward,Vector3.forward);
        rect.position=anchor.MultiplyPoint3x4(Point(position)+right*offset.x+up*offset.y-forward*offset.z);
        rect.rotation=anchor.rotation*Quaternion.LookRotation(forward,up);
        rect.localScale=new Vector3(Mathf.Max(.1f,style.instructionWidth)/500,Mathf.Max(.1f,style.instructionHeight)/250,1);
    }
    static Vector3 Point(ReachUnityPlatformBridge.Point p) => new Vector3(p.x,p.y,-p.z);
    static Vector3 Direction(ReachUnityPlatformBridge.Point p,Vector3 fallback) {
        if(p==null)return fallback;var v=Point(p);return v.sqrMagnitude>.5f?v.normalized:fallback;
    }
    public void AvoidOccluding(Vector3 viewer,Vector3 point) {
        if(root==null||!root.activeSelf)return;
        var ray=new Ray(viewer,point-viewer);var plane=new Plane(rect.forward,rect.position);
        if(!plane.Raycast(ray,out float distance)||distance>Vector3.Distance(viewer,point))return;
        var local=rect.InverseTransformPoint(ray.GetPoint(distance));
        if(Mathf.Abs(local.x)<250&&Mathf.Abs(local.y)<125)root.SetActive(false);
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
        text.alignment=TextAnchor.MiddleCenter;text.color=new Color(1,1,1,.96f);text.raycastTarget=false;text.supportRichText=false;
        text.horizontalOverflow=HorizontalWrapMode.Wrap;return text;
    }
    void EnsureView() {
        if(root!=null)return;
        Dispose();font=Resources.Load<Font>("ReachProgress/NanumGothic-Regular");
        if(font==null) { Debug.LogError("[ReachProgress] Bundled Korean font missing");return; }
        // Native UI rounded rectangle, not a raster screenshot of the Figma panel.
        corners=new Texture2D(128,128,TextureFormat.RGBA32,false);corners.wrapMode=TextureWrapMode.Clamp;
        var pixels=new Color[128*128];var borderPixels=new Color[pixels.Length];
        for(int y=0;y<128;y++)for(int x=0;x<128;x++) {
            var center=new Vector2(Mathf.Clamp(x,46,81),Mathf.Clamp(y,46,81));
            float distance=Vector2.Distance(new Vector2(x,y),center);
            float alpha=Mathf.Clamp01(46.5f-distance);
            pixels[y*128+x]=new Color(1,1,1,alpha);
            borderPixels[y*128+x]=new Color(1,1,1,alpha-Mathf.Clamp01(45.5f-distance));
        }
        corners.SetPixels(pixels);corners.Apply();rounded=Sprite.Create(corners,new Rect(0,0,128,128),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(46,46,46,46));
        borderTexture=new Texture2D(128,128,TextureFormat.RGBA32,false);borderTexture.wrapMode=TextureWrapMode.Clamp;borderTexture.SetPixels(borderPixels);borderTexture.Apply();
        borderSprite=Sprite.Create(borderTexture,new Rect(0,0,128,128),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(46,46,46,46));
        rect=Node("Reach Figma ball instruction",parent,new Vector2(500,250),Vector2.zero);root=rect.gameObject;
        root.transform.SetParent(null,true);var canvas=root.AddComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.overrideSorting=false;
        background=Box("Figma glass panel",rect,new Vector2(500,250),Vector2.zero,style.panel);
        var glass=Resources.Load<Material>("ReachProgress/ReachGlassPanel");
        if(glass!=null) { background.material=glass; background.type=Image.Type.Simple; }
        else Debug.LogWarning("[ReachProgress] URP glass material missing; using transparent UI fallback");
        var border=Box("Figma glass border",rect,new Vector2(500,250),Vector2.zero,new Color(1,1,1,.4f));border.sprite=borderSprite;
        var texture=Resources.Load<Texture2D>("ReachProgress/Glow");
        if(texture!=null) {
            var r=Node("Figma 690:1250 glow",rect,new Vector2(500,91),new Vector2(0,-79.5f));
            glow=r.gameObject.AddComponent<RawImage>();glow.texture=texture;glow.color=new Color(1,1,1,.2f);glow.raycastTarget=false;
            // Keep the original gradient clipped inside the rounded panel.
            // A standard UI mask preserves rounded clipping independently of the
            // graph's transparent alpha and its generated Canvas stencil pass.
            var clip=Box("Preparation glow clip",rect,new Vector2(500,250),Vector2.zero,Color.white);
            clip.gameObject.AddComponent<Mask>().showMaskGraphic=false;
            r.SetParent(clip.transform,false);
        }
        var badge=Box("Figma stage badge",rect,new Vector2(64,37),new Vector2(-198,86.5f),new Color(106/255f,106/255f,106/255f,.8f));
        stage=Label("Current stage",badge.transform,new Vector2(64,37),Vector2.zero,17);stage.supportRichText=true;
        stage.fontSize=51;stage.rectTransform.sizeDelta*=3;stage.rectTransform.localScale=Vector3.one/3;
        instruction=Label("Primary instruction",rect,new Vector2(1380,360),Vector2.zero,style.instructionSize*3);
        instruction.rectTransform.localScale=Vector3.one/3;
    }
    public void Hide() {if(root!=null)root.SetActive(false);}
    public void Dispose() {
        Release(root);Release(rounded);Release(corners);Release(borderSprite);Release(borderTexture);root=null;rect=null;glow=null;
    }
    static void Release(UnityEngine.Object obj) { if(obj==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(obj);else UnityEngine.Object.DestroyImmediate(obj); }
}
