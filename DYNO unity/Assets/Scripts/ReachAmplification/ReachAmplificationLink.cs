#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.XR.Hands;
using SuperVision.ExperimentalClimb;
using SuperVision.VirtualGloves;

namespace SuperVision.ReachAmplification
{
    // #44: boundary-based amplification of the paretic hand.
    // The Swift amplifier (Native/SwiftCore/ReachAmplification) does all math; this only
    // converts coordinates and applies the offset to
    //   - the displayed paretic glove (all joints), and
    //   - the grab CONTACT point (ClimbXRInput.ContactOffsetWorld): a hold is grabbed where
    //     the amplified glove touches it.
    // The wrist stays real, so rise and fast-pull checks use the patient's real movement.
    // While the paretic hand holds, the offset is frozen; after release it fades.
    //
    // Frames: the game frame is the course root placed at the head with a horizontal
    // forward at game start (+z forward). The measurement frame is the same idea with
    // −z forward, so only z flips. Assumes the user sits where they sat when measuring.
    //
    // Unity Editor: no Swift, so this stays inactive and the glove is shown 1:1.
    public sealed class ReachAmplificationLink : MonoBehaviour, IGlovePoseMapping
    {
        public float maxGain = 1.4f;
        public float onsetFraction = 0f;
        public float marginBase = .01f, marginExtra = .03f;
        public bool showDebug = true;

        public bool Active { get; private set; }
        public bool RequestedEnabled {get;private set;}=true;
        public bool Effective => Active && RequestedEnabled;
        /// 0 left, 1 right, -1 none (amplification off).
        public int PareticHand { get; private set; } = -1;
        public Vector3 WorldOffset { get; private set; }
        public float Gain { get; private set; } = 1;
        public int Phase { get; private set; }

        static readonly int WristIndex = XRHandJointID.Wrist.ToIndex();
        static readonly int KnuckleIndex = XRHandJointID.MiddleProximal.ToIndex();
        const float HoldRadius = ExperimentalClimbRun.HoldVisualSize * .5f;

        Transform frame;
        ExperimentalClimbRun rootRun;
        ExperimentalClimbRun run;
        readonly float[] output = new float[4];
        float[] centers = new float[0], radii = new float[0];
        readonly System.Collections.Generic.List<Vector3> pickupCentres = new System.Collections.Generic.List<Vector3>();
        float nextHoldSync;
#if UNITY_VISIONOS && !UNITY_EDITOR
        int lastHeld = -1;
#endif
        bool paused = true;
        bool developmentDisabled;
        Vector3 realPalm;
        bool palmVisible;
        GameObject debugRoot;
        Transform realMarker;
        TextMesh label;
        Material debugMaterial;
        public void SetDebugPresentation(bool visible) { if(debugRoot!=null)debugRoot.SetActive(visible); }

#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReachAmpLoadLatest(int hand);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReachAmpLoadSelected(int hand);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_PersonalizedInstallAmplification(string json);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReachAmpModelHand();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_ReachAmpConfigure(float maxGain, float onsetFraction, float marginBase, float marginExtra);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReachAmpSetHolds(float[] centers, float[] radii, int count);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReachAmpUpdate(float x, float y, float z, double time, int tracked, float[] output);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_ReachAmpSetHolding(int holding);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_ReachAmpReset();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReachAmpShowsDebug();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_ReachAmpDevelopmentDisabled();
#endif

        /// gameFrame: course root (head at game start, horizontal forward). material: base for debug markers.
        public void Initialize(Transform gameFrame, ExperimentalClimbRun climb, Material material, string workspaceJSON = null, int measuredHand = -1)
        {
            frame = gameFrame; run = rootRun = climb;
            // Keep one selection for the entire course, including its rope/stone sub-runs.
            // A restart constructs a new link and reads the same saved title preference.
#if UNITY_VISIONOS && !UNITY_EDITOR
            developmentDisabled = RC_ReachAmpDevelopmentDisabled() != 0;
#elif UNITY_EDITOR
            developmentDisabled = System.Environment.GetEnvironmentVariable("DYNO_DISABLE_AMPLIFICATION") == "1";
#endif
            RequestedEnabled = !developmentDisabled && (workspaceJSON == null || PersonalizedExperiment.AmplificationEnabled);
#if UNITY_VISIONOS && !UNITY_EDITOR
            int loaded;
            if (measuredHand >= 0)
            {
                loaded = RC_ReachAmpLoadSelected(measuredHand);
                if (loaded < 0) throw new System.InvalidOperationException("Selected measurement unavailable");
            }
            else
                loaded = workspaceJSON == null ? RC_ReachAmpLoadLatest(-1) : RC_PersonalizedInstallAmplification(workspaceJSON);
            Active = loaded == 1;
            PareticHand = measuredHand >= 0 ? measuredHand : (Active ? RC_ReachAmpModelHand() : -1);
            Active = Active && PareticHand >= 0;
            if (Active) { RC_ReachAmpConfigure(maxGain, onsetFraction, marginBase, marginExtra); RC_ReachAmpReset(); }
#endif
            Debug.Log(Active ? $"[ReachAmp] boundary loaded from {BoundarySource(workspaceJSON, measuredHand)}; amplifying {(PareticHand == 0 ? "left" : "right")} hand"
                             : "[ReachAmp] off: no completed measurement with a usable boundary (or Editor)");
            // ClimbXRInput lives on the same course root (added by ExperimentalClimbRun.Initialize).
            var input = climb != null ? climb.GetComponent<ClimbXRInput>() : null;
            if (input != null) input.ContactOffsetWorld = ContactOffset;
            if (showDebug && !developmentDisabled && DebugBuild()) CreateDebug(material);
        }

        /// On-screen debug displays (the status text above the glove, the real-palm dot, the HOLD
        /// TEST overlay and the hold text markers) only in the Xcode Debug configuration; never in
        /// Release builds. The Editor has no Swift and keeps them. Amplification never depends on it.
        public static bool DebugBuild()
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            return RC_ReachAmpShowsDebug() != 0;
#else
            return true;
#endif
        }

        /// Where the boundary came from, for the console. The development title's direct game
        /// uses the built-in synthetic course data (and its affected arm), not the user's measurement.
        string BoundarySource(string workspaceJSON, int measuredHand)
        {
            if (measuredHand >= 0) return "the selected measurement";
            if (workspaceJSON == null) return "the latest measurement";
            return ((run?.Layout as PersonalizedCourse)?.Input?.isSynthetic == true ||
                    (run?.Layout as FloatingDemoCourse)?.ReachPlan?.Input?.isSynthetic == true)
                ? "built-in synthetic course data" : "the course data";
        }

        /// World offset for a hand's grab contact: the paretic glove offset, zero otherwise.
        public Vector3 ContactOffset(int hand) => Effective && !paused && hand == PareticHand ? WorldOffset : Vector3.zero;

        // Called by VirtualGlovePresenter for each tracked update (Dynamic and BeforeRender).
        public void Map(int hand, IReadOnlyGlovePose source, GlovePose destination)
        {
            destination.Reset(source.Tracked, source.Timestamp);
            Vector3 offset = hand == PareticHand ? Amplify(source) : Vector3.zero;
            for (int i = 0; i < GlovePose.JointCount; i++)
                if (source.TryGetJoint(i, out var pose)) destination.SetJoint(i, new Pose(pose.position + offset, pose.rotation));
        }

        Vector3 Amplify(IReadOnlyGlovePose source)
        {
            WorldOffset = Vector3.zero; Gain = 1;
            if (!Effective || paused || frame == null) { palmVisible = false; return Vector3.zero; }
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (!source.Tracked || !source.TryGetJoint(WristIndex, out var wrist) || !source.TryGetJoint(KnuckleIndex, out var knuckle))
            {
                RC_ReachAmpUpdate(0, 0, 0, source.Timestamp, 0, output);
                palmVisible = false; return Vector3.zero;
            }
            // Same palm definition as the measurement: wrist–middle knuckle midpoint.
            realPalm = (wrist.position + knuckle.position) * .5f; palmVisible = true;
            var m = ToMeasurement(realPalm);
            Phase = RC_ReachAmpUpdate(m.x, m.y, m.z, source.Timestamp, 1, output);
            if (Phase < 0) return Vector3.zero;
            Gain = output[3];
            // Swift returns only the amplification offset (virtual − filtered palm). Adding it to
            // the real joints keeps the filter's lag off the glove: with G = 1 the glove is the hand.
            WorldOffset = OffsetFromMeasurement(new Vector3(output[0], output[1], output[2]));
#endif
            return WorldOffset;
        }

        public bool SetRequestedEnabled(bool value)
        {
            if(run!=null&&!run.IsPaused)return false;
            value = value && !developmentDisabled;
            if(RequestedEnabled==value)return true;
            RequestedEnabled=value;WorldOffset=Vector3.zero;Gain=1;Phase=0;palmVisible=false;
            run?.Motor?.Suspend();run?.AvailableSummit?.Suspend();
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_ReachAmpReset();lastHeld=-1;
#endif
            nextHoldSync=0;return true;
        }

        void LateUpdate()
        {
            if (rootRun?.Layout is FloatingDemoCourse course && course.ReachPlan != null)
            {
                var current = rootRun;
                while (current.Rope != null)
                {
                    var rope = current.Rope;
                    if (rope.Phase == DemoRopeTraverse.Stage.Main) current = rope.MainRun;
                    else if (rope.Phase == DemoRopeTraverse.Stage.ApproachStone && rope.StoneRun != null)
                    {
                        current = rope.StoneRun;
                        break;
                    }
                    else break;
                }
                if (current != run)
                {
                    if (run != null && run.TryGetComponent<ClimbXRInput>(out var previousInput))
                        previousInput.ContactOffsetWorld = null;
                    run = current;
                    if (run.TryGetComponent<ClimbXRInput>(out var nextInput))
                        nextInput.ContactOffsetWorld = ContactOffset;
                    WorldOffset = Vector3.zero;
                    Gain = 1;
                    nextHoldSync = 0;
#if UNITY_VISIONOS && !UNITY_EDITOR
                    RC_ReachAmpReset();
                    lastHeld = -1;
#endif
                }
            }
            if (run == null) { UpdateDebug(); return; }
            if (run.Layout is PersonalizedCourse && run.IsPaused)SetRequestedEnabled(PersonalizedExperiment.AmplificationEnabled);
            if (!Effective) { paused=run.IsPaused; if(run.Layout is PersonalizedCourse&&!(run.Layout is PersonalizedCourse limited&&limited.RuntimeSupportLimited))PersonalizedExperiment.Status(!RequestedEnabled?"증폭 꺼짐 · 양손 1:1":"증폭 사용 불가 · 측정 경계 모델 없음"); UpdateDebug(); return; }
            bool nowPaused = run.IsPaused;
#if UNITY_VISIONOS && !UNITY_EDITOR
            // Pause/countdown/completion: drop the offset at once (no motion is rewarded then).
            if (nowPaused && !paused) { RC_ReachAmpReset(); lastHeld = -1; }
            if (!nowPaused)
            {
                // Grabbed (with the amplified contact): freeze the offset. Released: let it fade.
                var grips = run.Summit != null ? run.Summit.Grips : run.Motor?.Grips;
                int held = grips != null ? grips.Held(PareticHand) : -1;
                if (held >= 0 && lastHeld < 0) RC_ReachAmpSetHolding(1);
                else if (held < 0 && lastHeld >= 0) RC_ReachAmpSetHolding(0);
                lastHeld = held;
                if (Time.unscaledTime >= nextHoldSync) { SyncHolds(); nextHoldSync = Time.unscaledTime + .2f; }
            }
#endif
            paused = nowPaused;
            if(run.Layout is PersonalizedCourse&&!(run.Layout is PersonalizedCourse personal&&personal.RuntimeSupportLimited))PersonalizedExperiment.Status(!RequestedEnabled?"증폭 꺼짐 · 양손 1:1":!Active?"증폭 사용 불가 · 측정 경계 모델 없음":"환측 증폭 켜짐 · 건측 1:1");
            UpdateDebug();
        }

        // Holds move with the scenery while climbing; Swift ignores updates during a reach.
        void SyncHolds()
        {
            var eligible=new System.Collections.Generic.List<int>();
            for(int n=0;n<run.Count;n++)if(run.Holds[n]!=null&&run.Holds[n].gameObject.activeInHierarchy&&(!(run.Layout is PersonalizedCourse p)||p.IsAvailable(n)))eligible.Add(n);
            // Gap items are reach targets too: the paretic glove is amplified toward them like a hold.
            pickupCentres.Clear(); run.CopyActivePickupCentres(pickupCentres);
            int count=eligible.Count+pickupCentres.Count;
            if (centers.Length != count * 3) { centers = new float[count * 3]; radii = new float[count]; }
            int i=0;
            foreach(int n in eligible) {
                // Use the final fitted CONTACT in the same moving course frame as acquisition.
                var local=run.Layout[n].position-Vector3.up*run.Motor.Height+(run.Summit?.Offset??Vector3.zero);
                var world=run.transform.TransformPoint(local);
                var contact=run.Holds[n].GetComponent<OrientedHoldContact>();
                if (run.Holds[n].UsesAuthoredVariant && contact!=null)
                    world=contact.Surface!=null ? contact.Surface.FrontPoint(.5f)
                        : contact.transform.TransformPoint(contact.LocalBounds.center);
                var p=ToMeasurement(world);
                centers[i*3]=p.x;centers[i*3+1]=p.y;centers[i*3+2]=p.z;radii[i]=HoldRadius;i++;
            }
            foreach(var world in pickupCentres) {
                var p=ToMeasurement(world);
                centers[i*3]=p.x;centers[i*3+1]=p.y;centers[i*3+2]=p.z;radii[i]=FloatingDemoCourse.PickupDiameter*.5f;i++;
            }
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_ReachAmpSetHolds(centers, radii, count);
#endif
        }

        Vector3 ToMeasurement(Vector3 world) { var l = frame.InverseTransformPoint(world); return new Vector3(l.x, l.y, -l.z); }
        // An offset is a vector: rotate (and scale) it, never add the frame's position.
        Vector3 OffsetFromMeasurement(Vector3 v) => frame.TransformVector(new Vector3(v.x, v.y, -v.z));

        void CreateDebug(Material material)
        {
            debugRoot = new GameObject("Reach amplification debug");
            debugRoot.transform.SetParent(transform, false);
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(marker.GetComponent<Collider>());
            marker.name = "Real paretic palm";
            marker.transform.SetParent(debugRoot.transform, false);
            marker.transform.localScale = Vector3.one * .02f;
            if (material != null) { debugMaterial = new Material(material) { color = Color.white }; marker.GetComponent<Renderer>().material = debugMaterial; }
            realMarker = marker.transform;
            var text = new GameObject("Amplification status");
            text.transform.SetParent(debugRoot.transform, false);
            label = text.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.font = font; text.GetComponent<MeshRenderer>().material = font.material;
            label.fontSize = 48; label.characterSize = .004f; label.anchor = TextAnchor.LowerCenter; label.color = Color.white;
        }

        void UpdateDebug()
        {
            if (debugRoot == null) return;
            var head = Camera.main != null ? Camera.main.transform : null;
            bool hand = Effective && palmVisible && !paused;
            realMarker.gameObject.SetActive(hand && WorldOffset.sqrMagnitude > 1e-6f);
            if (hand) realMarker.position = realPalm;
            // English only: the built-in font has no Hangul.
            string state = Phase == 2 ? "reaching" : Phase == 1 ? "resting" : "idle";
            label.text = !RequestedEnabled ? "AMP OFF · 1:1" : !Active ? "AMP OFF\nno completed measurement" :
                $"AMP {(PareticHand == 0 ? "L" : "R")}  G {Gain:F2}  {state}\noffset {WorldOffset.magnitude * 100f:F1} cm";
            Vector3 anchor = hand ? realPalm + WorldOffset + Vector3.up * .09f
                : frame != null ? frame.TransformPoint(new Vector3(0, -.3f, .6f)) : transform.position;
            label.transform.position = anchor;
            if (head != null) label.transform.rotation = Quaternion.LookRotation(anchor - head.position, Vector3.up);
        }

        void OnDestroy()
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (Active) RC_ReachAmpReset();
#endif
            if (debugMaterial != null) Destroy(debugMaterial);
            if (debugRoot != null) Destroy(debugRoot);
        }
    }
}
#endif
