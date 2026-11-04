using System;
using UnityEngine;
using UnityEngine.UI;

// Presentation snapshots only. No input handlers, measurement timers, or completion decisions.
[Serializable] public sealed class ReachSpatialProgressState {
    public bool visible; public string stream=""; public long sequence; public double generatedAt;
    public string attempt="", state="preparing", instruction="", status="", tracking="unknown";
    public string feedbackID="", feedbackKind="";
    public float motionProgress; // Current hold or guided movement progress, supplied by Swift.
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
        if(!float.IsFinite(data.motionProgress)||data.motionProgress<0||data.motionProgress>1)return false;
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
    public bool feedbackSound=true;
    [Range(0,1)] public float feedbackVolume=.22f;
    public Color panel=new Color(128/255f,128/255f,128/255f,.3f);
    public Color current=new Color(184/255f,1,0,1);
    public Color progressTint=new Color(184f/255f,1f,0f,.22f);
    public Color complete=new Color(.514f,.89f,.804f,1);
    public Color warning=new Color(1,.75f,.32f,1);
}
// Figma 690:1173 / 690:1245: one 500x250 glass-like instruction panel.
// Bottom-up panel fill and native-shape check; no folders, extra windows, or measurement decisions.
public sealed class ReachSpatialProgress : IDisposable {
    readonly ReachSpatialProgressStyle style; readonly Transform parent;
    readonly ReachMeasurementFeedback feedback=new ReachMeasurementFeedback();
    GameObject root,check; RectTransform rect; Text instruction,stage;
    Image motionFill;
    Image background; RawImage glow; Font font; Sprite rounded,borderSprite; Texture2D corners,borderTexture;
    // Preserve callers' lifetime accessors; both refer to the same sole panel.
    public GameObject Root => root;
    public GameObject InstructionRoot => root;
    public ReachSpatialProgress(Transform parent,ReachSpatialProgressStyle style) { this.parent=parent;this.style=style; }
    public void Apply(ReachSpatialProgressState data,Matrix4x4 anchor) {
        var feedbackPoint=data?.instructionAnchor;
        if(data==null || !data.visible || data.anchor==null || data.instructionAnchor==null) {
            feedback.Present(data,Vector3.zero,false,0);Hide();return;
        }
        EnsureView();if(root==null)return;
        feedback.Present(data,feedbackPoint!=null?anchor.MultiplyPoint3x4(Point(feedbackPoint)):Vector3.zero,style.feedbackSound,style.feedbackVolume);
        root.SetActive(true);
        Place(data.instructionAnchor,style.instructionOffset,data,anchor);
        bool checkedState=data.state=="startRecognized"||data.state=="movementCompleted"||data.state=="completed";
        instruction.gameObject.SetActive(!checkedState);check.SetActive(checkedState);
        stage.transform.parent.gameObject.SetActive(!checkedState);
        // Fill the glass Window itself, bottom to top; no separate track or bar.
        float fill=checkedState?1:Mathf.Clamp01(data.motionProgress);
        motionFill.rectTransform.sizeDelta=new Vector2(500,250*fill);
        motionFill.color=style.progressTint;
        motionFill.gameObject.SetActive(fill>0);
        instruction.text=data.instruction;instruction.fontSize=style.instructionSize*3;
        instruction.resizeTextForBestFit=true;instruction.resizeTextMinSize=60;instruction.resizeTextMaxSize=Mathf.Max(20,style.instructionSize)*3;
        stage.text="<color=#B8FF00>"+(data.stage+1)+"</color><color=#FFFFFF80>/3</color>";
        if(glow!=null)glow.gameObject.SetActive(fill>0);
    }
    public void PresentAboveBall(ReachSpatialProgressState data, ReachUnityPlatformBridge.Point ball, Matrix4x4 anchor, Transform viewer=null) {
        if(data==null || !data.visible || root==null) { Hide();return; }
        root.SetActive(true);
        Place(ball??data.anchor,ball!=null?new Vector3(0,style.ballInstructionLift,0):Vector3.zero,data,anchor);
        var ballWorld=anchor.MultiplyPoint3x4(Point(ball??data.anchor));
        if(ball!=null && viewer!=null) {
            // Keep the panel facing the viewer, with its top edge level under headset roll.
            var away=ballWorld-viewer.position;
            if(away.sqrMagnitude>.0001f) {
                var normal=away.normalized;
                var up=Vector3.ProjectOnPlane(Vector3.up,normal);
                if(up.sqrMagnitude<.0001f) {
                    // Directly overhead or underfoot, gravity alone cannot determine roll.
                    var referenceRight=anchor.MultiplyVector(Direction(data.right,Vector3.right));
                    up=Vector3.Cross(normal,referenceRight);
                }
                if(up.sqrMagnitude>.0001f) rect.rotation=Quaternion.LookRotation(normal,up);
                rect.position=ballWorld+rect.up*style.ballInstructionLift;
            }
        }
        feedback.Move(ballWorld);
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
            var center=new Vector2(Mathf.Clamp(x,36,91),Mathf.Clamp(y,36,91));
            float distance=Vector2.Distance(new Vector2(x,y),center);
            float alpha=Mathf.Clamp01(36.5f-distance);
            pixels[y*128+x]=new Color(1,1,1,alpha);
            borderPixels[y*128+x]=new Color(1,1,1,alpha-Mathf.Clamp01(35.5f-distance));
        }
        corners.SetPixels(pixels);corners.Apply();rounded=Sprite.Create(corners,new Rect(0,0,128,128),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(36,36,36,36));
        borderTexture=new Texture2D(128,128,TextureFormat.RGBA32,false);borderTexture.wrapMode=TextureWrapMode.Clamp;borderTexture.SetPixels(borderPixels);borderTexture.Apply();
        borderSprite=Sprite.Create(borderTexture,new Rect(0,0,128,128),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(36,36,36,36));
        rect=Node("Reach Figma ball instruction",parent,new Vector2(500,250),Vector2.zero);root=rect.gameObject;
        root.transform.SetParent(null,true);var canvas=root.AddComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.overrideSorting=false;
        background=Box("Figma glass panel",rect,new Vector2(500,250),Vector2.zero,style.panel);
        var glass=Resources.Load<Material>("ReachProgress/ReachGlassPanel");
        if(glass!=null) { background.material=glass; background.type=Image.Type.Simple; }
        else Debug.LogWarning("[ReachProgress] URP glass material missing; using transparent UI fallback");
        // Two nested clips keep the outer corners rounded and the rising edge flat.
        var clip=Box("Panel progress clip",rect,new Vector2(500,250),Vector2.zero,Color.white);
        clip.gameObject.AddComponent<Mask>().showMaskGraphic=false;
        var fillRect=Node("Panel progress fill",clip.transform,new Vector2(500,0),Vector2.zero);
        fillRect.anchorMin=fillRect.anchorMax=new Vector2(.5f,0);
        fillRect.pivot=new Vector2(.5f,0);
        motionFill=fillRect.gameObject.AddComponent<Image>();motionFill.color=style.progressTint;motionFill.raycastTarget=false;
        fillRect.gameObject.AddComponent<RectMask2D>();
        var texture=Resources.Load<Texture2D>("ReachProgress/Glow");
        if(texture!=null) {
            var r=Node("Figma fill-edge glow",fillRect,new Vector2(500,91),Vector2.zero);
            r.anchorMin=r.anchorMax=new Vector2(.5f,1);r.pivot=new Vector2(.5f,1);
            glow=r.gameObject.AddComponent<RawImage>();glow.texture=texture;glow.color=new Color(1,1,1,.2f);glow.raycastTarget=false;
        }
        var border=Box("Figma glass border",rect,new Vector2(500,250),Vector2.zero,new Color(1,1,1,.4f));border.sprite=borderSprite;
        var badge=Box("Figma stage badge",rect,new Vector2(64,37),new Vector2(-198,86.5f),new Color(106/255f,106/255f,106/255f,.8f));
        stage=Label("Current stage",badge.transform,new Vector2(64,37),Vector2.zero,17);stage.supportRichText=true;
        stage.fontSize=51;stage.rectTransform.sizeDelta*=3;stage.rectTransform.localScale=Vector3.one/3;
        instruction=Label("Primary instruction",rect,new Vector2(1380,360),Vector2.zero,style.instructionSize*3);
        instruction.rectTransform.localScale=Vector3.one/3;
        var checkRect=Node("Figma checkmark.circle.fill",rect,new Vector2(32,32),Vector2.zero);
        check=checkRect.gameObject;check.AddComponent<ReachCheckGraphic>().raycastTarget=false;check.SetActive(false);
    }
    public void Hide() {if(root!=null)root.SetActive(false);}
    public void Dispose() {
        feedback.Dispose();
        Release(root);Release(rounded);Release(corners);Release(borderSprite);Release(borderTexture);root=null;rect=null;glow=null;check=null;motionFill=null;
    }
    static void Release(UnityEngine.Object obj) { if(obj==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(obj);else UnityEngine.Object.DestroyImmediate(obj); }
}

// Unity equivalent of Figma's SF Symbol checkmark.circle.fill, using native UI geometry.
// This avoids platform-specific font glyphs and remains sharp at world-space panel scale.
public sealed class ReachCheckGraphic : MaskableGraphic {
    protected override void OnPopulateMesh(VertexHelper mesh) {
        mesh.Clear();const int segments=64;float radius=rectTransform.rect.width*.5f;
        var white=new Color(1,1,1,.96f);mesh.AddVert(Vector3.zero,white,Vector2.zero);
        for(int i=0;i<=segments;i++) {
            float a=2*Mathf.PI*i/segments;mesh.AddVert(new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius),white,Vector2.zero);
            if(i>0)mesh.AddTriangle(0,i,i+1);
        }
        var ink=new Color(.18f,.21f,.16f,1);
        Stroke(mesh,new Vector2(-.43f,0)*radius,new Vector2(-.1f,-.3f)*radius,.14f*radius,ink);
        Stroke(mesh,new Vector2(-.1f,-.3f)*radius,new Vector2(.47f,.36f)*radius,.14f*radius,ink);
    }
    static void Stroke(VertexHelper mesh,Vector2 a,Vector2 b,float halfWidth,Color color) {
        Vector2 d=(b-a).normalized,n=new Vector2(-d.y,d.x)*halfWidth;
        int i=mesh.currentVertCount;
        mesh.AddVert(a+n,color,Vector2.zero);mesh.AddVert(a-n,color,Vector2.zero);
        mesh.AddVert(b-n,color,Vector2.zero);mesh.AddVert(b+n,color,Vector2.zero);
        mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
    }
}
