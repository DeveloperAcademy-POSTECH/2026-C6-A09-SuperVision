using System;
using UnityEngine;
using UnityEngine.UI;

// Presentation snapshots only. No input handlers, measurement timers, or completion decisions.
[Serializable] public sealed class ReachSpatialProgressState {
    public bool visible; public string stream=""; public long sequence; public double generatedAt;
    public string attempt="", state="preparing", instruction="", status="", tracking="unknown";
    public string narration="", narrationClip="", handLabel=""; public bool remindsReturn, continuousSweep;
    public string feedbackID="", feedbackKind="";
    public long panelRevision;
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
    [Range(0,1)] public float feedbackVolume=.62f;
    public Color panel=new Color(128/255f,128/255f,128/255f,.3f);
    public Color current=new Color(184/255f,1,0,1);
    public Color progressTint=new Color(184f/255f,1f,0f,.3f);
    public Color complete=new Color(.514f,.89f,.804f,1);
    public Color warning=new Color(1,.75f,.32f,1);
}
// Figma 690:1173 / 690:1245: one 500x250 glass-like instruction panel.
// Bottom-up panel fill and native-shape check; no folders, extra windows, or measurement decisions.
public sealed class ReachSpatialProgress : IDisposable {
    readonly ReachSpatialProgressStyle style; readonly Transform parent;
    readonly ReachMeasurementFeedback feedback=new ReachMeasurementFeedback();
    GameObject root,check; RectTransform rect; Text instruction,stage;
    GameObject retrySparkles;
    Mesh retrySparkleMesh;
    Material retrySparkleMaterial;
    string retrySparkleAttempt;
    double retrySparkleStart;
    RawImage motionFill; Texture2D gradientTexture;
    Image background; Font font; Sprite rounded,borderSprite; Texture2D corners,borderTexture;
#if UNITY_VISIONOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int RC_ReachCopyInstructionImage(long revision, [System.Runtime.InteropServices.Out] byte[] output, int capacity);
    RawImage instructionSurface;
    Texture2D instructionTexture;
    long displayedRevision;
#endif
    public bool IsInstructionReady(long revision) {
#if UNITY_VISIONOS && !UNITY_EDITOR
        return revision > 0 && revision == displayedRevision && instructionSurface != null &&
            instructionSurface.enabled && root != null && root.activeInHierarchy;
#else
        return root != null && root.activeInHierarchy;
#endif
    }
    // Preserve callers' lifetime accessors; both refer to the same sole panel.
    public GameObject Root => root;
    public GameObject InstructionRoot => root;
    public ReachSpatialProgress(Transform parent,ReachSpatialProgressStyle style) { this.parent=parent;this.style=style; }
    public void Apply(ReachSpatialProgressState data,Matrix4x4 anchor) {
        if(data==null || !data.visible || data.anchor==null || data.instructionAnchor==null) {
            feedback.Present(data,Vector3.zero,false,0);Hide();return;
        }
        EnsureView();if(root==null)return;
        root.SetActive(true);
        Place(data.instructionAnchor,style.instructionOffset,data,anchor);
#if UNITY_VISIONOS && !UNITY_EDITOR
        ShowInstructionImage(data.panelRevision);
#else
        bool recognized = data.state == "startRecognized";
        bool completed = data.state == "movementCompleted" || data.state == "completed";
        bool checkedState = recognized || completed;
        instruction.gameObject.SetActive(!checkedState);check.SetActive(checkedState);
        var checkRect = (RectTransform)check.transform;
        checkRect.sizeDelta = Vector2.one * 36;
        checkRect.anchoredPosition = new Vector2(0, -12);
        stage.transform.parent.gameObject.SetActive(true);
        bool moving=data.state=="measuring" || data.state=="returning" || data.state=="trackingLost";
        float fill = completed ? 1f : moving ? data.motionProgress : 0f;
        var fillRect = motionFill.rectTransform;
        float height = 250 * fill;
        fillRect.sizeDelta = new Vector2(500, height);
        fillRect.anchoredPosition = new Vector2(0, (height - 250) / 2);
        motionFill.texture = gradientTexture;
        motionFill.uvRect = new Rect(0, 0, 1, checkedState ? .95f : 1);
        motionFill.color = Color.white;
        motionFill.gameObject.SetActive(fill>0);
        instruction.text=data.instruction;instruction.fontSize=style.instructionSize*3;
        bool retrying = data.state == "sweepRetry";
        instruction.lineSpacing = retrying ? 1.25f : 1;
        instruction.rectTransform.anchoredPosition = retrying ? new Vector2(0, -10) : Vector2.zero;
        instruction.resizeTextForBestFit=true;instruction.resizeTextMinSize=60;instruction.resizeTextMaxSize=Mathf.Max(20,style.instructionSize)*3;
        var badge = (RectTransform)stage.transform.parent;
        badge.anchoredPosition = new Vector2(-190, 87);
        stage.text = data.handLabel;
#endif
    }
#if UNITY_VISIONOS && !UNITY_EDITOR
    void ShowInstructionImage(long revision) {
        if (revision == 0) { instructionSurface.enabled = false; return; }
        if (revision != displayedRevision) {
            instructionSurface.enabled = false;
            int size = -RC_ReachCopyInstructionImage(revision, null, 0);
            if (size <= 0) return;
            var png = new byte[size];
            if (RC_ReachCopyInstructionImage(revision, png, size) != size ||
                !ImageConversion.LoadImage(instructionTexture, png)) return;
            displayedRevision = revision;
        }
        instructionSurface.enabled = true;
    }
#endif
    public void PresentAboveBall(ReachSpatialProgressState data, ReachUnityPlatformBridge.Point ball, Matrix4x4 anchor, Transform viewer=null) {
        if(data==null || !data.visible || root==null) { Hide();return; }
        root.SetActive(true);
        Place(ball??data.anchor,ball!=null?new Vector3(0,style.ballInstructionLift,0):Vector3.zero,data,anchor);
        var ballWorld=anchor.MultiplyPoint3x4(Point(ball??data.anchor));
        if (ball != null) {
            // Follow the ball vertically, but face the viewer in yaw only.
            // Looking down at a low ball must not pitch or roll its card.
            rect.position = ballWorld + Vector3.up * style.ballInstructionLift;
            if (viewer != null) {
                var forward = Vector3.ProjectOnPlane(ballWorld - viewer.position, Vector3.up);
                if (forward.sqrMagnitude < .0001f)
                    forward = Vector3.ProjectOnPlane(rect.forward, Vector3.up);
                if (forward.sqrMagnitude < .0001f) forward = Vector3.forward;
                rect.rotation = Quaternion.LookRotation(forward, Vector3.up);
            }
        }
        feedback.Present(data,ballWorld,style.feedbackSound,style.feedbackVolume);
        feedback.Move(ballWorld);
        PresentRetrySparkles(data, ballWorld, ball != null);
    }
    void PresentRetrySparkles(ReachSpatialProgressState data, Vector3 ballWorld, bool hasBall) {
        if (!hasBall || data.state != "sweepRetry") {
            if (retrySparkles != null) retrySparkles.SetActive(false);
            return;
        }
        var now = Time.realtimeSinceStartupAsDouble;
        if (retrySparkleAttempt != data.attempt) {
            retrySparkleAttempt = data.attempt;
            retrySparkleStart = now;
        }
        float progress = (float)((now - retrySparkleStart) / .42);
        if (progress >= 1) {
            if (retrySparkles != null) retrySparkles.SetActive(false);
            return;
        }
        if (retrySparkles == null) {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (shader == null) return;
            retrySparkles = new GameObject("Reach retry sparkles");
            retrySparkles.transform.SetParent(parent, false);
            retrySparkleMaterial = new Material(shader) { color = Color.white };
            retrySparkleMesh = new Mesh { name = "Reach retry sparkle shapes" };
            var vertices = new Vector3[18];
            var triangles = new int[48];
            for (int star = 0; star < 2; star++) {
                int center = star * 9;
                vertices[center] = star == 0 ? new Vector3(.068f, .044f, 0) : new Vector3(-.061f, .035f, 0);
                for (int vertex = 0; vertex < 8; vertex++) {
                    float angle = Mathf.PI * vertex / 4;
                    float radius = (vertex % 2 == 0 ? .018f : .005f) * (star == 0 ? 1 : .65f);
                    vertices[center + 1 + vertex] = vertices[center] + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * radius;
                    int triangle = (star * 8 + vertex) * 3;
                    triangles[triangle] = center;
                    triangles[triangle + 1] = center + 1 + (vertex + 1) % 8;
                    triangles[triangle + 2] = center + 1 + vertex;
                }
            }
            retrySparkleMesh.vertices = vertices;
            retrySparkleMesh.triangles = triangles;
            retrySparkles.AddComponent<MeshFilter>().sharedMesh = retrySparkleMesh;
            retrySparkles.AddComponent<MeshRenderer>().sharedMaterial = retrySparkleMaterial;
        }
        retrySparkles.SetActive(true);
        var effect = retrySparkles.transform;
        effect.SetPositionAndRotation(ballWorld - rect.forward * .05f, rect.rotation);
        effect.localScale = Vector3.one * Mathf.Lerp(.72f, 1.15f, Mathf.Sin(Mathf.PI * progress));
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
#if UNITY_VISIONOS && !UNITY_EDITOR
        rect = Node("SwiftUI ball instruction", parent, new Vector2(500, 250), Vector2.zero);
        root = rect.gameObject;
        rect.SetParent(null, true);
        root.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        instructionSurface = root.AddComponent<RawImage>();
        instructionSurface.raycastTarget = false;
        instructionSurface.enabled = false;
        instructionTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        instructionTexture.wrapMode = TextureWrapMode.Clamp;
        instructionSurface.texture = instructionTexture;
#else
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
        // The rounded stencil clips a single translucent wash.
        var clip=Box("Panel progress clip",rect,new Vector2(500,250),Vector2.zero,Color.white);
        clip.gameObject.AddComponent<Mask>().showMaskGraphic=false;
        var fillRect=Node("Panel progress fill",clip.transform,new Vector2(500,250),Vector2.zero);
        // Sampling beyond the ramp clamps to either solid tint or clear. Shifting its UV
        // origin sweeps just one soft edge through the panel, without a moving overlay.
        gradientTexture = new Texture2D(1, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pale = new Color(247/255f, 1, 225/255f, .20f);
        for (int y = 0; y < gradientTexture.height; y++) {
            float t = (float)y / (gradientTexture.height - 1);
            var color = Color.Lerp(pale, style.progressTint, Mathf.Clamp01(t / .95f));
            color.a *= 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.95f, 1, t));
            gradientTexture.SetPixel(0, y, color);
        }
        gradientTexture.Apply(false, true);
        motionFill=fillRect.gameObject.AddComponent<RawImage>();motionFill.texture=gradientTexture;
        motionFill.color=style.progressTint;motionFill.raycastTarget=false;
        var border=Box("Figma glass border",rect,new Vector2(500,250),Vector2.zero,new Color(1,1,1,.4f));border.sprite=borderSprite;
        var badge=Box("Figma hand badge",rect,new Vector2(64,37),new Vector2(0,86.5f),new Color(106/255f,106/255f,106/255f,.8f));
        stage=Label("Current hand",badge.transform,new Vector2(64,37),Vector2.zero,17);stage.supportRichText=true;
        stage.fontSize=51;stage.rectTransform.sizeDelta*=3;stage.rectTransform.localScale=Vector3.one/3;
        instruction=Label("Primary instruction",rect,new Vector2(1380,360),Vector2.zero,style.instructionSize*3);
        instruction.rectTransform.localScale=Vector3.one/3;
        var checkRect=Node("Figma checkmark.circle.fill",rect,new Vector2(52,52),Vector2.zero);
        check=checkRect.gameObject;
        var checkImage=check.AddComponent<RawImage>();
        checkImage.texture=Resources.Load<Texture2D>("ReachProgress/Check");
        checkImage.raycastTarget=false;check.SetActive(false);
#endif
    }
    public void Hide() {
        if (root != null) root.SetActive(false);
        if (retrySparkles != null) retrySparkles.SetActive(false);
    }
    public void Dispose() {
        feedback.Dispose();
        Release(retrySparkles); Release(retrySparkleMesh); Release(retrySparkleMaterial);
        retrySparkles = null;
#if UNITY_VISIONOS && !UNITY_EDITOR
        Release(instructionTexture);
        displayedRevision = 0;
#endif
        Release(root);Release(gradientTexture);Release(rounded);Release(corners);Release(borderSprite);Release(borderTexture);root=null;rect=null;check=null;motionFill=null;
    }
    static void Release(UnityEngine.Object obj) { if(obj==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(obj);else UnityEngine.Object.DestroyImmediate(obj); }
}
