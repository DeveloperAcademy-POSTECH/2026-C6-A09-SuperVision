using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

// Step 1 only. No ROM estimates, obstacle checks, candidates or climbing evaluation.
public sealed class ReachMeasurementPreview : MonoBehaviour
{
    public ReachPalmSource source;
    public MeasurementOrigin origin;
    public Transform head;
    public Material markerMaterial;
    public string Status { get; private set; } = "Choose a hand, then start";
    public bool Recording { get; private set; }
    public int SampleCount => samples.Count;
    public string LastSavedPath { get; private set; } = "";
    const int MaxSamples = 18000; // bounded memory, about 10 minutes at 30 Hz
    [Serializable] public class Sample { public double time; public Vector3 position; public int segment; }
    [Serializable] public class Report {
        public int schemaVersion = 1;
        public string kind = "palm-trajectory-preview";
        public string createdAt;
        public string hand;
        public bool simulated;
        public string coordinateSystem = "meters; frozen initial head; +X right, +Y up, -Z forward";
        public string palmMethod = "wrist-middleProximal midpoint";
        public Vector3 originWorld;
        public Quaternion originRotationUnity;
        public string limitation = "Observed trajectory only; not full ROM or verified free space. Segments never bridge tracking gaps.";
        public List<Sample> samples;
    }
    readonly List<Sample> samples = new List<Sample>();
    readonly List<GameObject> trails = new List<GameObject>();
    readonly List<Material> materials = new List<Material>();
    readonly Dictionary<Color, Material> materialCache = new Dictionary<Color, Material>();
    LineRenderer line;
    GameObject wristDot, knuckleDot, palmDot, axes;
    double started, lastAccepted, lastRawTime;
    Vector3 lastRaw;
    bool hasRaw;
    int segment;
    float nextPoll;
#if UNITY_VISIONOS && !UNITY_EDITOR
    [DllImport("__Internal")] static extern int RC_MeasurementPopCommand();
    [DllImport("__Internal")] static extern void RC_MeasurementPublish(int state, int count, int tracked, int simulated);
    [DllImport("__Internal")] static extern void RC_MeasurementSetActive(int active);
    [DllImport("__Internal")] static extern void RC_MeasurementPublishMessage([MarshalAs(UnmanagedType.LPUTF8Str)] string message, int right);
    [DllImport("__Internal")] static extern void RC_OpenRehabSettings();
#endif
    void Start() {
        if (source == null || origin == null) { Status = "Missing measurement references"; enabled = false; return; }
        if (head == null && Camera.main != null) head = Camera.main.transform;
        wristDot = Dot("Wrist (blue)", Color.cyan, 0.015f);
        knuckleDot = Dot("Middle knuckle (yellow)", Color.yellow, 0.015f);
        palmDot = Dot("Palm midpoint (green)", Color.green, 0.022f);
        source.Observed += OnObservation;
#if UNITY_VISIONOS && !UNITY_EDITOR
        RC_MeasurementSetActive(1);
        RC_MeasurementPublish(0, 0, 0, 0);
        RC_OpenRehabSettings();
#endif
    }
    GameObject Dot(string title, Color color, float size) {
        var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dot.name = title; dot.transform.SetParent(transform, false); dot.transform.localScale = Vector3.one * size;
        Destroy(dot.GetComponent<Collider>());
        dot.GetComponent<Renderer>().sharedMaterial = Material(color);
        dot.SetActive(false); return dot;
    }
    Material Material(Color color) {
        if (materialCache.TryGetValue(color, out var cached)) return cached;
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        if (shader == null) throw new InvalidOperationException("Unlit shader not available. Check URP configuration.");
        var mat = markerMaterial != null ? new Material(markerMaterial) : new Material(shader);
        mat.color = color; materials.Add(mat); materialCache[color] = mat; return mat;
    }
    public void StartRecording() {
        if (Recording) return;
        if (samples.Count != 0) { Status = "Clear the old recording before starting again"; return; }
        if (!HeadValid()) { Status = "Waiting for tracked head and horizontal forward direction"; return; }
        if (!source.IsValid) { Status = "Show the selected hand before starting"; return; }
        if (!origin.Capture(head)) { Status = "Look forward and try again"; return; }
        started = Time.realtimeSinceStartupAsDouble;
        lastAccepted = double.NegativeInfinity; hasRaw = false; segment = 0;
        Recording = true; Status = "Recording actual observed palm positions";
        DrawAxes();
    }
    bool HeadValid() {
        if (head == null) return false;
#if !UNITY_EDITOR
        var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (!device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) || !tracked) return false;
#endif
        return ReachPalmSource.Finite(head.position);
    }
    public void StopRecording() { Recording = false; BreakSegment(); Status = "Stopped. Save JSON or clear to measure again"; }
    public void SelectHand(bool right) {
        if (Recording || samples.Count != 0) { Status = "Clear the recording before changing hands"; return; }
        source.SelectHand(right); BreakSegment();
        Status = right ? "Right hand selected" : "Left hand selected";
    }
    public void ClearRecording() {
        Recording = false; samples.Clear(); origin.Clear(); BreakSegment();
        foreach (var trail in trails) Destroy(trail);
        trails.Clear(); if (axes != null) Destroy(axes);
        LastSavedPath = ""; Status = "Cleared. Choose a hand and start again";
    }
    void BreakSegment() { line = null; hasRaw = false; }
    void OnObservation(Vector3 wrist, Vector3 knuckle, double now, bool valid) {
        wristDot.SetActive(valid); knuckleDot.SetActive(valid); palmDot.SetActive(valid);
        if (!valid) { BreakSegment(); return; }
        var palm = (wrist + knuckle) * 0.5f;
        wristDot.transform.position = wrist; knuckleDot.transform.position = knuckle; palmDot.transform.position = palm;
        if (!Recording) return;
        if (!HeadValid()) { BreakSegment(); Status = "Head tracking unavailable; no samples recorded"; return; }
        // Match the source prototype's abrupt-jump exclusion. Next fresh frame starts a new segment.
        bool jump = hasRaw && now - lastRawTime < 0.15 && Vector3.Distance(lastRaw, palm) > 0.08f;
        bool gap = hasRaw && now - lastRawTime > 0.25;
        lastRaw = palm; lastRawTime = now; hasRaw = true;
        if (jump || gap) { line = null; Status = "Tracking discontinuity; segment separated"; return; }
        if (now - lastAccepted < 1.0 / 30.0) return;
        if (samples.Count >= MaxSamples) { StopRecording(); Status = "Recording limit reached; save JSON"; return; }
        lastAccepted = now;
        if (line == null) {
            segment++;
            var obj = new GameObject("Observed trajectory " + segment);
            obj.transform.SetParent(transform, false); trails.Add(obj);
            line = obj.AddComponent<LineRenderer>(); line.useWorldSpace = true;
            line.sharedMaterial = Material(Color.green); line.startWidth = line.endWidth = 0.004f;
            line.positionCount = 0;
        }
        var sample = new Sample { time = now - started, position = origin.ToMeasurement(palm), segment = segment };
        samples.Add(sample);
        line.positionCount++; line.SetPosition(line.positionCount - 1, origin.ToWorld(sample.position));
        Status = "Recording (" + samples.Count + " samples)";
    }
    void DrawAxes() {
        axes = new GameObject("Frozen measurement axes (10cm)");
        axes.transform.SetParent(transform, false);
        Vector3[] ends = { Vector3.right, Vector3.up, Vector3.back };
        Color[] colors = { Color.red, Color.green, Color.blue };
        for (int i = 0; i < 3; i++) {
            var obj = new GameObject("Axis " + i); obj.transform.SetParent(axes.transform, false);
            var axis = obj.AddComponent<LineRenderer>(); axis.sharedMaterial = Material(colors[i]);
            axis.useWorldSpace = true; axis.startWidth = axis.endWidth = 0.003f; axis.positionCount = 2;
            axis.SetPosition(0, origin.ToWorld(Vector3.zero)); axis.SetPosition(1, origin.ToWorld(ends[i] * 0.1f));
        }
    }
    public void SaveJson() {
        if (Recording || samples.Count == 0) { Status = "Stop a non-empty recording before saving"; return; }
        try {
            var folder = Path.Combine(Application.persistentDataPath, source.IsSimulated ? "DemoTrajectories" : "PalmTrajectories");
            Directory.CreateDirectory(folder);
            var report = new Report { createdAt = DateTime.UtcNow.ToString("O"), hand = source.rightHand ? "right" : "left", simulated = source.IsSimulated,
                originWorld = origin.transform.position, originRotationUnity = origin.transform.rotation, samples = samples };
            LastSavedPath = Path.Combine(folder, Guid.NewGuid() + ".json");
            File.WriteAllText(LastSavedPath, JsonUtility.ToJson(report, true));
            Status = "JSON saved"; Debug.Log("[ReachMeasurement] Saved: " + LastSavedPath);
        } catch (Exception e) { Status = "Save failed: " + e.Message; Debug.LogException(e); }
    }
    void Update() {
        if (!source.IsValid) {
            if (palmDot != null) { wristDot.SetActive(false); knuckleDot.SetActive(false); palmDot.SetActive(false); }
            BreakSegment();
        }
#if UNITY_EDITOR
        var keys = Keyboard.current;
        if (keys != null) {
            if (keys.spaceKey.wasPressedThisFrame) { if (Recording) StopRecording(); else StartRecording(); }
            if (keys.backspaceKey.wasPressedThisFrame) ClearRecording();
            if (keys.enterKey.wasPressedThisFrame) SaveJson();
            if (keys.tabKey.wasPressedThisFrame) SelectHand(!source.rightHand);
        }
#endif
#if UNITY_VISIONOS && !UNITY_EDITOR
        if (Time.unscaledTime >= nextPoll) {
            nextPoll = Time.unscaledTime + 0.1f;
            switch (RC_MeasurementPopCommand()) {
                case 1: SelectHand(false); break;
                case 2: SelectHand(true); break;
                case 3: StartRecording(); break;
                case 4: StopRecording(); break;
                case 5: ClearRecording(); break;
                case 6: SaveJson(); break;
            }
            RC_MeasurementPublishMessage(Status, source.rightHand ? 1 : 0);
            RC_MeasurementPublish(Recording ? 1 : (samples.Count > 0 ? 2 : 0), samples.Count, source.IsValid ? 1 : 0, source.IsSimulated ? 1 : 0);
        }
#endif
    }
    void OnApplicationPause(bool paused) { if (paused && Recording) StopRecording(); }
    void OnDisable() {
        if (source != null) source.Observed -= OnObservation;
        Recording = false;
#if UNITY_VISIONOS && !UNITY_EDITOR
        RC_MeasurementSetActive(0);
#endif
    }
    void OnDestroy() { foreach (var mat in materials) if (mat != null) Destroy(mat); }
}
