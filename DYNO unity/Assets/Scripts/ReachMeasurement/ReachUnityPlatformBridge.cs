using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.VisionOS;
using UnityEngine.XR.Management;

// Only attached to the measurement scene. Existing climbing scenes and their tracker are unchanged.
[DefaultExecutionOrder(-10000)]
public sealed class ReachUnityPlatformBridge : MonoBehaviour
{
    [Serializable] public class Point { public float x,y,z; public Point(Vector3 p) { x=p.x; y=p.y; z=-p.z; } }
    [Serializable] public class Hand { public bool tracked,skeletonKnown,skeletonAvailable,wristValid,knuckleValid; public float sourceAge; public double sourceTime; public int trackedKnuckleCount; public Point trackedPalmCenter,wristReferencedPalmCenter; public bool wristReferencedPalmValid; public Point wrist=new Point(Vector3.zero),knuckle=new Point(Vector3.zero); }
    [Serializable] public class Surface { public string id,kind; public float[] matrix; public float width,depth; }
    [Serializable] public class Sensors {
        public string narrationAttempt; public int completedCue;
        public bool immersiveReady,providerRunning,headValid,planesRunning,gameplayHandsReady;
        public float[] head; public Hand left=new Hand(),right=new Hand();
        public Surface[] planes=Array.Empty<Surface>(); public int handPermission,worldPermission; public string error="";
    }
    [Serializable] public class Display {
        public long presentationID;
        public ReachSpatialProgressState spatialProgress;
        public bool hasResultReview;
        public ReachResultWorldView.Data resultReview;
        public int resultSelection;
        public bool hasTarget,hasPalm,hasStart,hasGuidanceBall,showStartMarker;
        public Point[] pathPreview;
        public Point guidanceBall; public double guidanceProgress; public string guidanceState;
        public Point target,palm,start; public float radius; public Point[] trail,guides; public int route; public bool demo; public bool showTrail; public int[] trailSegments; public string trailKey;
    }
    readonly List<XRHandSubsystem> handSystems=new List<XRHandSubsystem>();
    VisionOSLoader loader;
    SuperVision.CourseStart.DevelopmentCourseController course;
    float nextHandRecovery;
    bool originalHandsRunning; int lastControl=-1;
    XRHandSubsystem hands; Camera headCamera; Transform trackingSpace; ARPlaneManager planes;
    double handsAt=double.NegativeInfinity; Hand left=new Hand(),right=new Hand();
    int handPermission,worldPermission; float publishAt,planeAt; float diagnosticAt; Surface[] surfaces=Array.Empty<Surface>();
    [Header("Display-only hand trail")]
    [Min(.0001f)] public float trailThickness=.005f;
    [Range(1,90)] public float trailRefreshHz=20;
    [Header("Directional guide ball (not a contact target)")]
    [SerializeField] GameObject target;
    [Min(.01f)] public float guidanceBallDiameter=.12f;
    public Color trailColor=new Color(1f,1f,1f,.94f);
    double nextTrailUpdate; string shownTrailKey;
    byte[] displayBytes=new byte[32768]; string lastDisplay=""; Display display;
    GameObject palm,start,region; readonly List<GameObject> trail=new List<GameObject>(),guides=new List<GameObject>();
    ReachObservedTrail observedTrail;
    ReachPathPreview pathPreview;
    ReachResultWorldView resultView;
#if UNITY_VISIONOS && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void RC_ReachSpeak([MarshalAs(UnmanagedType.LPUTF8Str)] string text);
    [DllImport("__Internal")] static extern void RC_ReachStopSpeech();
    [DllImport("__Internal")] static extern int RC_ReachSpeechFinished();
    readonly ReachGuidanceNarration narration = new ReachGuidanceNarration(RC_ReachSpeak, RC_ReachStopSpeech, () => RC_ReachSpeechFinished() != 0);
    [DllImport("__Internal")] static extern void RC_ReachPresentationReady(long id);
    bool presentationPaused;
    long acknowledgedPresentation;
    Coroutine presentationRoutine;
    void OnEnable() {
        acknowledgedPresentation = 0;
        presentationRoutine = StartCoroutine(AcknowledgePresentation());
    }
    System.Collections.IEnumerator AcknowledgePresentation() {
        // Do not dismiss the native introduction merely because a packet arrived.
        // Allow a frame with the ball and decoded instruction texture to render first.
        var endOfFrame = new WaitForEndOfFrame();
        while (true) {
            yield return endOfFrame;
            if (presentationPaused || display == null || display.presentationID <= 0 ||
                display.presentationID == acknowledgedPresentation || !VisionOS.IsImmersiveSpaceReady() ||
                headCamera == null || !headCamera.isActiveAndEnabled || target == null || !target.activeInHierarchy ||
                !display.hasGuidanceBall || spatialProgress == null || display.spatialProgress == null ||
                !spatialProgress.IsInstructionReady(display.spatialProgress.panelRevision)) continue;
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) || !tracked) continue;
            RC_ReachPresentationReady(display.presentationID);
            acknowledgedPresentation = display.presentationID;
        }
    }
    ulong lastRenderVersion = ulong.MaxValue;
    [DllImport("__Internal")] static extern ulong RC_ReachRenderVersion();
#endif
    public ReachSpatialProgressStyle progressStyle=new ReachSpatialProgressStyle();
    ReachSpatialProgress spatialProgress;
    readonly ReachSpatialProgressInbox progressInbox=new ReachSpatialProgressInbox();
    [SerializeField] Material markerTemplate;
    Material markerMaterial,transparentMaterial; int route=-1;
    IntPtr diagnosticStatePointer,diagnosticReadPointer; int diagnosticNativeState=-2,diagnosticReadResult=-2;
    bool previousBackground,demoInitialized,reportedPlaneSnapshot; Matrix4x4 demoAnchor;
#if UNITY_VISIONOS && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void RC_ReachPublishSensors([MarshalAs(UnmanagedType.LPUTF8Str)] string json);
    [DllImport("__Internal")] static extern int RC_ReachReadControl();
    [DllImport("__Internal")] static extern int RC_DevelopmentSystemSuspended();
    [DllImport("__Internal")] static extern int RC_ReachReadPalmsWithWristReference(IntPtr provider,[Out] int[] flags,[Out] float[] positions,[Out] double[] sourceTimes,[Out] int[] fallbackValid);
    [DllImport("__Internal")] static extern void RC_ReachResetWristReferences();
    [DllImport("__Internal")] static extern int RC_ReachProviderState(IntPtr provider);
    [DllImport("__Internal")] static extern int RC_ReachCopyPlaneExtent(IntPtr provider,ulong idLow,ulong idHigh,[Out] float[] matrix,out float width,out float height);
    [DllImport("__Internal")] static extern int RC_ReachCopyRender([Out] byte[] bytes,int capacity);
    [DllImport("__Internal")] static extern void RC_OpenRehabSettings();
#endif
    void Awake() {
        // Sample visualization is independent of XRHandSubsystem and native providers.
        HideSampleHandVisualization(gameObject.scene);
        previousBackground=Application.runInBackground;
#if UNITY_VISIONOS && !UNITY_EDITOR
        // visionOS revokes the process' GPU submission permission as soon as the
        // immersive space/app backgrounds. Keeping Unity's player loop alive at
        // that point produced thousands of BackgroundExecutionNotPermitted Metal
        // errors and eventually a SIGKILL on a cold first entry.
        Application.runInBackground=false;
#else
        Application.runInBackground=true;
#endif
        headCamera=Camera.main;
        if(headCamera!=null) { headCamera.clearFlags=CameraClearFlags.SolidColor; headCamera.backgroundColor=Color.clear; }
        if(headCamera!=null) trackingSpace=headCamera.transform.parent;
        VisionOS.AuthorizationChanged+=AuthorizationChanged;
        var shader=markerTemplate!=null ? markerTemplate.shader : Shader.Find("Universal Render Pipeline/Unlit");
        if(shader==null) { Debug.LogError("[ReachUnity] Missing unlit material"); enabled=false; return; }
        if(target==null) { Debug.LogError("[ReachUnity] Missing guidance ball in the measurement scene"); enabled=false; return; }
        markerMaterial=new Material(shader); markerMaterial.color=Color.white;
        observedTrail=new ReachObservedTrail(transform,markerMaterial);
        pathPreview=new ReachPathPreview(transform,markerMaterial);
        target.SetActive(false);
        palm=Dot("Observed palm (blue, measured)",0.016f,new Color(.12f,.5f,1f));
        start=Dot("Movement start",0.024f,Color.blue);
        region=Dot("Saved palm start position",.09f,new Color(1f,1f,1f,.5f));
        transparentMaterial=region.GetComponent<Renderer>().material;
        transparentMaterial.SetOverrideTag("RenderType","Transparent");
        transparentMaterial.SetFloat("_Surface",1); transparentMaterial.SetFloat("_ZWrite",0);
        transparentMaterial.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        transparentMaterial.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        transparentMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); transparentMaterial.renderQueue=3000;
#if UNITY_VISIONOS && !UNITY_EDITOR
        loader=XRGeneralSettings.Instance?.Manager?.activeLoader as VisionOSLoader;
        course=FindFirstObjectByType<SuperVision.CourseStart.DevelopmentCourseController>();
        originalHandsRunning=loader!=null && loader.handSubsystem!=null && loader.handSubsystem.running;
        if((RC_ReachReadControl()&1)==0 && loader!=null) loader.StopHandSubsystem();
#endif
        Debug.Log("[ReachUnity] Full ReachMeasure platform bridge ready");
    }
    public static int HideSampleHandVisualization(UnityEngine.SceneManagement.Scene scene) {
        int hidden=0;
        foreach(var root in scene.GetRootGameObjects()) foreach(var node in root.GetComponentsInChildren<Transform>(true)) {
            if(node.name!="Right Hand Tracking" && node.name!="Left Hand Tracking") continue;
            // The sample mesh controller would re-enable its renderer on tracking acquisition.
            foreach(var component in node.GetComponentsInChildren<MonoBehaviour>(true))
                if(component!=null && component.GetType().Name=="XRHandMeshController") component.enabled=false;
            foreach(var renderer in node.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { renderer.enabled=false; hidden++; }
        }
        return hidden;
    }
    void AuthorizationChanged(VisionOSAuthorizationEventArgs args) {
        if(args.type==VisionOSAuthorizationType.HandTracking) handPermission=(int)args.status;
        if(args.type==VisionOSAuthorizationType.WorldSensing) worldPermission=(int)args.status;
        Debug.Log("[ReachUnity] Authorization "+args.type+" = "+args.status);
    }
    public static float[] CanonicalMatrix(Matrix4x4 unity) {
        var flip=Matrix4x4.Scale(new Vector3(1,1,-1)); var value=flip*unity*flip;
        var output=new float[16]; for(int c=0;c<4;c++) for(int r=0;r<4;r++) output[c*4+r]=value[r,c]; return output;
    }
    public static Matrix4x4 PlaneSnapshotToWorld(Matrix4x4 tracking, float[] originFromExtent) {
        if(originFromExtent==null || originFromExtent.Length!=16) throw new ArgumentException("Expected a 4x4 plane snapshot");
        var extent=Matrix4x4.identity;
        for(int c=0;c<4;c++) for(int r=0;r<4;r++) extent[r,c]=originFromExtent[c*4+r];
        var flip=Matrix4x4.Scale(new Vector3(1,1,-1));
        return tracking*flip*extent*flip;
    }
    static Vector3 UnityPoint(Point p) { return new Vector3(p.x,p.y,-p.z); }
    Hand ReadHand(XRHand hand, bool jointsUpdated) {
        var result=new Hand { tracked=hand.isTracked, skeletonKnown=true, skeletonAvailable=hand.isTracked && jointsUpdated };
        Pose wrist,knuckle;
        result.wristValid=jointsUpdated && hand.isTracked && trackingSpace!=null && hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out wrist);
        if(result.wristValid && hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out wrist)) result.wrist=new Point(trackingSpace.TransformPoint(wrist.position));
        result.knuckleValid=jointsUpdated && hand.isTracked && trackingSpace!=null && hand.GetJoint(XRHandJointID.MiddleProximal).TryGetPose(out knuckle);
        if(result.knuckleValid && hand.GetJoint(XRHandJointID.MiddleProximal).TryGetPose(out knuckle)) result.knuckle=new Point(trackingSpace.TransformPoint(knuckle.position));
        return result;
    }
    void OnHands(XRHandSubsystem source,XRHandSubsystem.UpdateSuccessFlags flags,XRHandSubsystem.UpdateType type) {
        if(type!=XRHandSubsystem.UpdateType.Dynamic) return;
        var l = ReadHand(source.leftHand,(flags&XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints)!=0);
        var r = ReadHand(source.rightHand,(flags&XRHandSubsystem.UpdateSuccessFlags.RightHandJoints)!=0);
        gameplayHandsAt = (l.tracked && l.wristValid && l.knuckleValid) ||
            (r.tracked && r.wristValid && r.knuckleValid) ? Time.realtimeSinceStartupAsDouble : double.NegativeInfinity;
#if UNITY_VISIONOS && !UNITY_EDITOR
        return; // Read the coherent raw native snapshot below, including skeleton validity.
#else
        handsAt=Time.realtimeSinceStartupAsDouble;
        left=ReadHand(source.leftHand,(flags&XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints)!=0);
        right=ReadHand(source.rightHand,(flags&XRHandSubsystem.UpdateSuccessFlags.RightHandJoints)!=0);
#endif
    }
    double gameplayHandsAt = double.NegativeInfinity;
    void Update() {
#if UNITY_VISIONOS && !UNITY_EDITOR
        int control=RC_ReachReadControl();
        // Native recovery turns the transport control off before Unity receives
        // its interruption generation. Without this guard the still-Playing
        // course immediately forces XR Hands back on in that one-frame window,
        // leaving the provider in a Stopped/Running race after Home returns.
        bool nativeSystemSuspended = RC_DevelopmentSystemSuspended() != 0;
        if (!nativeSystemSuspended && course != null && course.courseView != null && course.courseView.Demo != SuperVision.ExperimentalClimb.DemoTerrain.None &&
            !course.SystemSuspended && (course.CurrentPhase == SuperVision.CourseStart.DevelopmentCourseController.Phase.Preparing ||
            course.CurrentPhase == SuperVision.CourseStart.DevelopmentCourseController.Phase.Countdown ||
            course.CurrentPhase == SuperVision.CourseStart.DevelopmentCourseController.Phase.Playing))
            control |= 1;
        var activeLoader = XRGeneralSettings.Instance?.Manager?.activeLoader as VisionOSLoader;
        if (loader != activeLoader) { loader = activeLoader; lastControl = -1; }
        bool needsRestart = (control & 1) != 0 && loader != null &&
            (loader.handSubsystem == null || !loader.handSubsystem.running) && Time.unscaledTime >= nextHandRecovery;
        if((control!=lastControl || needsRestart) && loader!=null) {
            RC_ReachResetWristReferences();
            if((control&1)!=0) {
                if(loader.handSubsystem==null) loader.CreateHandSubsystem();
                loader.StartHandSubsystem();
                nextHandRecovery = Time.unscaledTime + 1f;
            } else loader.StopHandSubsystem();
            lastControl=control;
        }
#endif
        if(hands==null || !hands.running) {
            if(hands!=null) hands.updatedHands-=OnHands;
            hands=null; handSystems.Clear(); SubsystemManager.GetSubsystems(handSystems);
            foreach(var item in handSystems) if(item.running) { hands=item; hands.updatedHands+=OnHands; break; }
        }
#if UNITY_VISIONOS && !UNITY_EDITOR
        if((control&1)!=0 && planes==null && trackingSpace!=null && trackingSpace.parent!=null) {
            var rig=trackingSpace.parent.gameObject;
            planes=rig.GetComponent<ARPlaneManager>() ?? rig.AddComponent<ARPlaneManager>();
            planes.requestedDetectionMode=PlaneDetectionMode.Horizontal|PlaneDetectionMode.Vertical|PlaneDetectionMode.NotAxisAligned;
        }
        if(planes!=null) planes.enabled=(control&1)!=0;
        if(Time.unscaledTime>=publishAt) {
            publishAt=Time.unscaledTime+1f/30f;
            var snapshot=Snapshot();
            RC_ReachPublishSensors(JsonUtility.ToJson(snapshot));
            if(Debug.isDebugBuild && Array.IndexOf(Environment.GetCommandLineArgs(),"--reach-device-diagnostics")>=0 && Time.unscaledTime>=diagnosticAt) {
                diagnosticAt=Time.unscaledTime+1;
                var manager=XRGeneralSettings.Instance?.Manager;
                var active=manager?.activeLoader;
                Debug.Log("[ReachDevice][Provider] control="+control+
                    " manager="+(manager!=null)+" initialized="+(manager!=null && manager.isInitializationComplete)+
                    " activeLoader="+(active!=null ? active.GetType().Name : "none")+
                    " cachedLoader="+(loader!=null)+" cachedIsActive="+ReferenceEquals(loader,active)+
                    " loaderHandExists="+(loader!=null && loader.handSubsystem!=null)+
                    " loaderHandRunning="+(loader!=null && loader.handSubsystem!=null && loader.handSubsystem.running)+
                    " selectedSubsystem="+(hands!=null ? hands.subsystemDescriptor.id : "none")+
                    " selectedRunning="+(hands!=null && hands.running)+
                    " registry={"+ReachVisionOSNativeAccess.DescribeHandProviders()+"}"+
                    " statePointer=0x"+diagnosticStatePointer.ToInt64().ToString("x")+
                    " readPointer=0x"+diagnosticReadPointer.ToInt64().ToString("x")+
                    " nativeState="+diagnosticNativeState+" readResult="+diagnosticReadResult+
                    " nativeSampleAge="+(Time.realtimeSinceStartupAsDouble-handsAt));
                Debug.Log("[ReachDevice][Unity] ready="+snapshot.immersiveReady+" head="+snapshot.headValid+
                    " provider="+snapshot.providerRunning+" control="+control+" camera="+(headCamera!=null)+
                    " space="+(trackingSpace!=null)+" alpha="+Graphics.preserveFramebufferAlpha+
                    " planes="+snapshot.planesRunning+"/"+snapshot.planes.Length+
                    " left="+JsonUtility.ToJson(snapshot.left)+" right="+JsonUtility.ToJson(snapshot.right));
            }
            ulong version = RC_ReachRenderVersion();
            if (version != lastRenderVersion) {
                int size=RC_ReachCopyRender(displayBytes,displayBytes.Length);
                if(size<0) { displayBytes=new byte[Math.Max(displayBytes.Length*2,-size)]; size=RC_ReachCopyRender(displayBytes,displayBytes.Length); }
                if(size>0) {
                    string json=Encoding.UTF8.GetString(displayBytes,0,size);
                    if(json!=lastDisplay) { lastDisplay=json; display=JsonUtility.FromJson<Display>(json); }
                    lastRenderVersion = version;
                }
            }
        }
#endif
        if(display!=null) Render(display);
    }
    Hand NativeHand(int[] flags,float[] positions,double[] sourceTimes,int[] fallbackValid,int hand) {
        int f=hand*4,p=hand*6;
        var result=new Hand { tracked=flags[f]!=0,skeletonKnown=true,skeletonAvailable=flags[f+1]!=0,
            wristValid=flags[f+2]!=0,knuckleValid=flags[f+3]!=0,sourceAge=positions[12+hand],sourceTime=sourceTimes[hand] };
        if(trackingSpace==null) { result.wristValid=false;result.knuckleValid=false;return result; }
        result.trackedKnuckleCount=flags[8+hand];
        int palm=14+3*hand;
        if(result.trackedKnuckleCount>=1 || fallbackValid[hand]!=0) {
            var center=new Point(trackingSpace.TransformPoint(new Vector3(positions[palm],positions[palm+1],-positions[palm+2])));
            if(result.trackedKnuckleCount>=1) result.trackedPalmCenter=center;
            else { result.wristReferencedPalmCenter=center; result.wristReferencedPalmValid=true; }
        }
        result.wrist=new Point(trackingSpace.TransformPoint(new Vector3(positions[p],positions[p+1],-positions[p+2])));
        result.knuckle=new Point(trackingSpace.TransformPoint(new Vector3(positions[p+3],positions[p+4],-positions[p+5])));
        return result;
    }
    Sensors Snapshot() {
        string nativeError="";
        bool nativeHandsRunning=hands!=null && hands.running;
        diagnosticStatePointer=diagnosticReadPointer=IntPtr.Zero;
        diagnosticNativeState=diagnosticReadResult=-2;
#if UNITY_VISIONOS && !UNITY_EDITOR
        if((RC_ReachReadControl()&1)!=0) {
            foreach(var provider in ReachVisionOSNativeAccess.ActiveProviders())
                if(RC_ReachProviderState(provider)==3) nativeError=SuperVision.CourseStart.DynoInterfaceLanguage.Text("공간 추적이 중단됐어요. 측정을 종료하고 다시 시작해주세요.", "Surroundings tracking stopped. End the measurement and start again.");
            var flags=new int[10];var positions=new float[20];var sourceTimes=new double[2];var fallbackValid=new int[2];
            diagnosticStatePointer=ReachVisionOSNativeAccess.HandProvider;
            diagnosticNativeState=RC_ReachProviderState(diagnosticStatePointer);
            nativeHandsRunning=diagnosticNativeState==1;
            diagnosticReadPointer=ReachVisionOSNativeAccess.HandProvider;
            diagnosticReadResult=RC_ReachReadPalmsWithWristReference(diagnosticReadPointer,flags,positions,sourceTimes,fallbackValid);
            if(diagnosticReadResult!=0) {
                left=NativeHand(flags,positions,sourceTimes,fallbackValid,0);right=NativeHand(flags,positions,sourceTimes,fallbackValid,1);handsAt=Time.realtimeSinceStartupAsDouble;
            } else { left=new Hand();right=new Hand(); }
        }
#endif
        bool headTracked=false;
        var headDevice=InputDevices.GetDeviceAtXRNode(XRNode.Head);
        headDevice.TryGetFeatureValue(CommonUsages.isTracked,out headTracked);
#if UNITY_VISIONOS && !UNITY_EDITOR
        if(!headTracked || trackingSpace==null) RC_ReachResetWristReferences();
#endif
        if(Time.unscaledTime>=planeAt) {
            planeAt=Time.unscaledTime+.2f; var list=new List<Surface>();
            if(planes!=null && planes.enabled) foreach(var plane in planes.trackables) {
                if(plane.trackingState!=TrackingState.Tracking || plane.subsumedBy!=null) continue;
                var classification=plane.classifications;
                string kind=(classification&PlaneClassifications.Table)!=0 ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("책상·테이블", "Table or desk") :
                    (classification&PlaneClassifications.SeatOfAnyType)!=0 ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("의자", "Chair") :
                    (classification&PlaneClassifications.WallFace)!=0 ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("벽", "Wall") :
                    (classification&PlaneClassifications.Floor)!=0 ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("바닥", "Floor") :
                    (classification&PlaneClassifications.DoorFrame)!=0 ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("문", "Door") :
                    (classification&PlaneClassifications.WindowFrame)!=0 ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("창", "Window") :
                    (classification&PlaneClassifications.Ceiling)!=0 ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("천장", "Ceiling") : SuperVision.CourseStart.DynoInterfaceLanguage.Text("주변 물체", "Nearby object");
                var matrix=Matrix4x4.TRS(plane.center,plane.transform.rotation,Vector3.one);
                float width=plane.size.x,depth=plane.size.y;
#if UNITY_VISIONOS && !UNITY_EDITOR
                var extentValues=new float[16];
                if(trackingSpace==null || RC_ReachCopyPlaneExtent(ReachVisionOSNativeAccess.PlaneProvider,
                    plane.trackableId.subId1,plane.trackableId.subId2,extentValues,out width,out depth)==0) continue;
                // Native snapshot includes originFromAnchor * anchorFromExtent together.
                matrix=PlaneSnapshotToWorld(trackingSpace.localToWorldMatrix,extentValues);
                if(!reportedPlaneSnapshot) { reportedPlaneSnapshot=true; Debug.Log("[ReachUnity] Retained plane snapshot available"); }
#endif
                list.Add(new Surface { id=plane.trackableId.ToString(),kind=kind,matrix=CanonicalMatrix(matrix),width=width,depth=depth });
            }
            surfaces=list.ToArray();
        }
        bool fresh=Time.realtimeSinceStartupAsDouble-handsAt<.25;
        return new Sensors {
#if UNITY_VISIONOS && !UNITY_EDITOR
            narrationAttempt=narration.Attempt, completedCue=narration.CompletedCue,
#endif
            immersiveReady=VisionOS.IsImmersiveSpaceReady(),providerRunning=nativeHandsRunning,
            gameplayHandsReady=hands!=null && hands.running && Time.realtimeSinceStartupAsDouble-gameplayHandsAt<.25,
            headValid=headTracked && headCamera!=null,head=CanonicalMatrix(headCamera!=null ? headCamera.transform.localToWorldMatrix : Matrix4x4.identity),
            left=fresh ? left : new Hand(),right=fresh ? right : new Hand(),
            planesRunning=planes!=null && planes.enabled && planes.subsystem!=null && planes.subsystem.running,
            planes=surfaces,handPermission=handPermission,worldPermission=worldPermission,
            error=!string.IsNullOrEmpty(nativeError) ? nativeError : ARSession.state==ARSessionState.Unsupported ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("이 기기에서 공간 추적을 사용할 수 없어요", "Surroundings tracking is unavailable on this device.") : "" };
    }
    GameObject Dot(string title,float diameter,Color color) {
        var obj=GameObject.CreatePrimitive(PrimitiveType.Sphere); obj.name=title; obj.transform.SetParent(transform,false);
        obj.transform.localScale=Vector3.one*diameter; Destroy(obj.GetComponent<Collider>());
        var mat=new Material(markerMaterial);
        mat.color=color; obj.GetComponent<Renderer>().sharedMaterial=mat;
        obj.SetActive(false); return obj;
    }
    void Place(GameObject obj,Point point,bool visible,float diameter) {
        visible=visible && point!=null; obj.SetActive(visible);
        if(!visible) return;
        var desired=UnityPoint(point);
        if(display.demo && demoInitialized) desired=demoAnchor.MultiplyPoint3x4(desired);
        // Keep freezes exact; raw samples are untouched.
        obj.transform.position=desired; // Unity guidance clock owns guide progress, including freezes.
        obj.transform.localScale=Vector3.one*diameter;
    }
    void Pool(List<GameObject> objects,Point[] points,float size,Color color,string title) {
        int count=points==null ? 0 : points.Length;
        while(objects.Count<count) objects.Add(Dot(title,size,color));
        for(int i=0;i<objects.Count;i++) Place(objects[i],i<count ? points[i] : null,i<count,size);
    }
    public void Render(Display frame) {
        display=frame;
        if(frame.demo && !demoInitialized && headCamera!=null) {
            demoAnchor=Matrix4x4.TRS(headCamera.transform.position,headCamera.transform.rotation,Vector3.one)*Matrix4x4.Translate(Vector3.down*1.35f); demoInitialized=true;
        }
        if(!frame.demo) demoInitialized=false;
        if (frame.hasResultReview && frame.resultReview != null) {
            if (resultView == null) resultView = new ReachResultWorldView(markerMaterial);
            resultView.Show(frame.resultReview, frame.resultSelection, frame.demo ? demoAnchor : Matrix4x4.identity,
                            headCamera != null ? headCamera.transform : null);
        } else if (resultView != null) { resultView.Dispose(); resultView = null; }
        var now=ReachSpatialProgressInbox.Now;
        progressInbox.Receive(frame.spatialProgress,now);
#if UNITY_VISIONOS && !UNITY_EDITOR
        narration.Present(progressInbox.Current(now), Time.realtimeSinceStartupAsDouble);
#endif
        if(spatialProgress==null)spatialProgress=new ReachSpatialProgress(transform,progressStyle);
        spatialProgress.Apply(progressInbox.Current(now),frame.demo&&demoInitialized?demoAnchor:Matrix4x4.identity);
        var currentProgress=progressInbox.Current(now);
        spatialProgress.PresentAboveBall(currentProgress,frame.hasGuidanceBall?frame.guidanceBall:null,frame.demo&&demoInitialized?demoAnchor:Matrix4x4.identity,headCamera!=null?headCamera.transform:null);
        if(!frame.hasGuidanceBall && headCamera!=null) {
            if(frame.hasPalm)AvoidPanelOcclusion(frame.palm,frame.demo);
            if(frame.showTrail&&frame.trail!=null)foreach(var point in frame.trail)AvoidPanelOcclusion(point,frame.demo);
        }
        // Keep sensor packets and reference transforms intact; this is visibility only.
        // The translucent marker is the captured palm position, independent of the moving guide.
        Place(target,frame.guidanceBall,frame.hasGuidanceBall,guidanceBallDiameter);
        pathPreview?.Present(frame.hasGuidanceBall ? frame.pathPreview : null,
            frame.demo && demoInitialized ? demoAnchor : Matrix4x4.identity,
            headCamera != null ? headCamera.transform : null, Time.unscaledTimeAsDouble);
        if(target.activeSelf && headCamera!=null) {
            // The model's ivory focus mark faces the viewer along its local +Z axis.
            var toViewer=headCamera.transform.position-target.transform.position;
            if(toViewer.sqrMagnitude>1e-6f) target.transform.rotation=Quaternion.LookRotation(toViewer,headCamera.transform.up);
        }
        Place(palm,frame.palm,false,.016f);
        Place(start,frame.start,false,.024f); Place(region,frame.start,frame.showStartMarker && frame.radius>0 && currentProgress!=null && currentProgress.visible,2*frame.radius);
        // Clear immediately at movement/attempt boundaries, even when throttling geometry updates.
        if(shownTrailKey!=frame.trailKey) { observedTrail?.Dispose(); nextTrailUpdate=0; shownTrailKey=frame.trailKey; }
        if(!frame.showTrail || string.IsNullOrEmpty(frame.trailKey)) { observedTrail?.Dispose(); nextTrailUpdate=0; }
        else if(Time.realtimeSinceStartupAsDouble>=nextTrailUpdate) {
            observedTrail?.Apply(frame,demoAnchor,trailThickness,trailColor);
            nextTrailUpdate=Time.realtimeSinceStartupAsDouble+1.0/Mathf.Max(1,trailRefreshHz);
        }
        Pool(trail,null,.005f,Color.white,"Observed trail");
        Pool(guides,null,.009f,new Color(.514f,.89f,.804f,.35f),"Guide"); route=frame.route;
    }
    void AvoidPanelOcclusion(Point point,bool demo) {
        if(point==null)return;var world=UnityPoint(point);
        if(demo&&demoInitialized)world=demoAnchor.MultiplyPoint3x4(world);
        spatialProgress.AvoidOccluding(headCamera.transform.position,world);
    }
    void OnDisable() {
#if UNITY_VISIONOS && !UNITY_EDITOR
        if (presentationRoutine != null) StopCoroutine(presentationRoutine);
        presentationRoutine = null;
        narration.Suspend();
#endif
        pathPreview?.Hide();
        spatialProgress?.Hide(); resultView?.Dispose(); resultView=null;
    }
    void OnApplicationPause(bool paused) {
#if UNITY_VISIONOS && !UNITY_EDITOR
        presentationPaused = paused;
        if(paused) {
            pathPreview?.Hide();
            RC_ReachPublishSensors(JsonUtility.ToJson(Snapshot()));
        }
#endif
    }
    void OnDestroy() {
#if UNITY_VISIONOS && !UNITY_EDITOR
        RC_ReachResetWristReferences();
#endif
        resultView?.Dispose();
        spatialProgress?.Dispose();
        observedTrail?.Dispose();
#if UNITY_VISIONOS && !UNITY_EDITOR
        // Do not re-enable a background player loop while teardown is happening
        // after an immersive-space dismissal.
        Application.runInBackground=false;
#else
        Application.runInBackground=previousBackground;
#endif
#if UNITY_VISIONOS && !UNITY_EDITOR
        if(originalHandsRunning && loader!=null) loader.StartHandSubsystem();
#endif
        if(hands!=null) hands.updatedHands-=OnHands;
        VisionOS.AuthorizationChanged-=AuthorizationChanged;
        foreach(var renderer in GetComponentsInChildren<Renderer>(true))
            if ((target == null || !renderer.transform.IsChildOf(target.transform)) && renderer.sharedMaterial != pathPreview?.Material)
                Destroy(renderer.sharedMaterial);
        pathPreview?.Dispose();
        if(markerMaterial!=null) Destroy(markerMaterial);
    }
}
