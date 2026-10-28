using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

// Shared trajectory recorder with an optional three-movement flow with observed round-trip completion and manual fallback. Observed-point range summary only; no clinical ROM, obstacle or candidate calculations.
public sealed class ReachMeasurementPreview : MonoBehaviour
{
    public ReachPalmSource source;
    public MeasurementOrigin origin;
    public Transform head;
    public Material markerMaterial;
    public bool useThreeMovementFlow = true;
    public bool automaticMovementCompletion = true;
    readonly ReachRoundTripDetector roundTrip = new ReachRoundTripDetector();
    double lastRoundTripObservation = double.NegativeInfinity;
    public ReachMovementFlow Flow { get; } = new ReachMovementFlow();
    public bool IsPaused => useThreeMovementFlow && Flow.IsPaused;
    public int CurrentGapCount => quality.GapCount(Flow.MovementIndex);
    public double CurrentMissingSeconds => quality.MissingSeconds(Flow.MovementIndex);
    public double CurrentRestSeconds => quality.RestSeconds(Flow.MovementIndex, Math.Max(0, Time.realtimeSinceStartupAsDouble - started));
    public bool SessionActive => useThreeMovementFlow ? Flow.Active : Recording;
    public bool CanSelectHand => !SessionActive && samples.Count == 0 && (!useThreeMovementFlow || Flow.State == ReachMovementFlow.Phase.Ready);
    public string MovementTitle => ReachMovementFlow.Titles[Flow.MovementIndex];
    public string MovementGuidance => Flow.State == ReachMovementFlow.Phase.Preparing ? ReachMovementFlow.Preparations[Flow.MovementIndex] :
        ReachMovementFlow.Instructions[Flow.MovementIndex] + "\n" + (automaticMovementCompletion ? roundTrip.Guidance : "수동 완료 모드: 마쳤다면 ‘이 동작 마치기’를 누르세요.");
    public const string NotImplemented = "미구현: 주변 공간 검사 · 홀드 후보 계산 · 추정 영역 · 홀드 배치";
    public string Status { get; private set; } = "Choose a hand, then start";
    public bool Recording { get; private set; }
    public int SampleCount => samples.Count;
    public string LastSavedPath { get; private set; } = "";
    const int MaxSamples = 18000; // bounded memory, about 10 minutes at 30 Hz
    [Serializable] public class Sample { public double time; public Vector3 position; public int segment; public int movementIndex; public string movementId; public string recordingPhase; }
    [Serializable] public class MovementRecord {
        public int movementIndex; public string movementId; public double startedAt; public double endedAt;
        public int sampleCount; public bool manuallyCompleted;
        public bool automaticallyCompleted; public string completionReason;
        public int trackingGapCount; public double missingTrackingSeconds; public double userRestSeconds;
    }
    [Serializable] public class Report {
        public int schemaVersion = 5;
        public int inputContractVersion = 1;
        public string kind = "palm-trajectory-preview";
        public string createdAt;
        public string sampleTimeReference = "monotonic seconds since measurement start (including recognition/preparation/rest); createdAt is snapshot UTC, not per-point wall time";
        public bool isFinalized;
        public CoordinateReference coordinateReference;
        public EnvironmentCheck environmentCheck = new EnvironmentCheck();
        public ReachObservedRange rangeSummary;
        public string hand;
        public bool simulated;
        public string coordinateSystem = "meters; frozen initial head; +X right, +Y up, -Z forward";
        public string palmMethod = "wrist-middleProximal midpoint";
        public Vector3 originWorld;
        public Quaternion originRotationUnity;
        public string limitation = "Observed trajectory only; not full ROM or verified free space. Segments never bridge tracking gaps.";
        public List<Sample> samples;
        public bool completed;
        public string flowState;
        public string completionPolicy = "observed continuous round-trip heuristic with manual fallback; no clinical movement/ROM/safety validation";
        public bool automaticCompletionEnabled;
        public string roundTripPolicy = ReachRoundTripDetector.Policy;
        public string unimplemented = NotImplemented;
        public List<MovementRecord> movements;
        public List<ReachTrackingQuality.Gap> trackingGaps;
        public List<ReachTrackingQuality.Rest> userRests;
        public string trackingQualityPolicy = "active measurement only, excluding preparation and intentional rest; gap spans first to last invalid app observation, never extended to recovery/close; single invalid observation has duration zero; no inference of missing coordinates or exact sensor failure time; combined hand/joint failure cannot identify which joint failed";
    }
    [Serializable] public class CoordinateReference {
        public bool isCaptured;
        public string reference = "initialHead";
        public string units = "meters";
        public string xPositive = "right", yPositive = "gravityUp", zPositive = "backward";
        public string forward = "negativeZ";
        public string unityLocalFromPosition = "(x,y,-z)";
        public Vector3 originWorld;
        public Quaternion originRotationUnity;
    }
    [Serializable] public class EnvironmentCheck {
        public string status = "notPerformed";
        public string reason = "deferred; no real-world surface/obstacle inspection implemented";
        public bool obstacleClearanceVerified = false;
    }
    readonly ReachTrackingQuality quality = new ReachTrackingQuality();
    readonly List<Sample> samples = new List<Sample>();
    readonly List<MovementRecord> movements = new List<MovementRecord>();
    int movementSampleStart;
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
    [DllImport("__Internal")] static extern void RC_MeasurementPublishQuality(int paused, int gaps, float missingSeconds, float restSeconds);
    [DllImport("__Internal")] static extern void RC_MeasurementPublishFlow(int phase, int movement, int remaining,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string title, [MarshalAs(UnmanagedType.LPUTF8Str)] string guidance);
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
        if (SessionActive) return;
        if (useThreeMovementFlow && Flow.State != ReachMovementFlow.Phase.Ready) { Status = "기록을 지우고 다시 시작해주세요"; return; }
        if (samples.Count != 0) { Status = "Clear the old recording before starting again"; return; }
        if (!HeadValid()) { Status = "Waiting for tracked head and horizontal forward direction"; return; }
        if (!useThreeMovementFlow && !source.IsValid) { Status = "Show the selected hand before starting"; return; }
        if (!origin.Capture(head)) { Status = "Look forward and try again"; return; }
        started = Time.realtimeSinceStartupAsDouble;
        lastAccepted = double.NegativeInfinity; hasRaw = false; segment = 0;
        if (useThreeMovementFlow) {
            Flow.Start(started); Recording = false; Status = "선택한 손을 인식하고 있어요";
        } else { Recording = true; Status = "Recording actual observed palm positions"; }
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
    public void PauseMeasurement() { SetUserPaused(true, Time.realtimeSinceStartupAsDouble); }
    public void ResumeMeasurement() { SetUserPaused(false, Time.realtimeSinceStartupAsDouble); }
    void SetUserPaused(bool pause, double now) {
        if (!useThreeMovementFlow) return;
        if (pause) {
            if (!Flow.Pause()) return;
            quality.BeginRest(Math.Max(0, now - started), Flow.MovementIndex);
            Status = "휴식 중 · 좌표와 추적 누락을 기록하지 않아요";
        } else {
            if (!Flow.Resume()) return;
            quality.EndRest(Math.Max(0, now - started), "resumed");
            Status = "같은 동작을 이어갑니다. 손을 인식한 위치부터 기록해요";
        }
        Recording = !Flow.IsPaused; BreakSegment(); lastAccepted = double.NegativeInfinity;
    }
    void ObserveQuality(double now, bool accepted, string reason) {
        if (!Recording || IsPaused || (useThreeMovementFlow && Flow.State != ReachMovementFlow.Phase.Measuring)) return;
        quality.Observe(Math.Max(0, now - started), useThreeMovementFlow ? Flow.MovementIndex : -1, accepted, reason);
    }
    string UnavailableReason => source.IsValid ? "unknownUnavailable" : source.QualityReason;
    public void StopRecording() {
        if (useThreeMovementFlow && !Flow.Active) return;
        if (useThreeMovementFlow && Flow.State == ReachMovementFlow.Phase.Measuring) CloseMovement("interrupted", Time.realtimeSinceStartupAsDouble);
        quality.CloseGap("sessionEnded"); quality.EndRest(Math.Max(0, Time.realtimeSinceStartupAsDouble - started), "sessionEnded");
        Flow.Interrupt(); Recording = false; BreakSegment();
        Status = "전체 측정을 종료했어요. 중단 기록을 저장하거나 초기화하세요";
    }
    public void CompleteCurrentMovement() { FinishMovement("manual", Time.realtimeSinceStartupAsDouble); }
    void FinishMovement(string reason, double now) {
        if (!useThreeMovementFlow || Flow.State != ReachMovementFlow.Phase.Measuring || IsPaused) return;
        CloseMovement(reason, now); Flow.CompleteMovement(); Recording = false; BreakSegment();
        Status = Flow.State == ReachMovementFlow.Phase.Completed ? "세 동작 기록을 마쳤어요. JSON을 저장할 수 있어요" : "다음 동작을 준비해요";
    }
    void CloseMovement(string reason, double now) {
        if (movements.Count == 0) return;
        quality.CloseGap(reason == "interrupted" ? "sessionEnded" : "movementCompleted");
        quality.EndRest(Math.Max(0, now - started), "sessionEnded");
        var record = movements[movements.Count - 1];
        record.endedAt = Math.Max(record.startedAt, now - started);
        record.sampleCount = samples.Count - movementSampleStart;
        record.completionReason = reason;
        record.manuallyCompleted = reason == "manual";
        record.automaticallyCompleted = reason == "automaticRoundTrip";
        record.trackingGapCount = quality.GapCount(record.movementIndex);
        record.missingTrackingSeconds = quality.MissingSeconds(record.movementIndex);
        record.userRestSeconds = quality.RestSeconds(record.movementIndex, record.endedAt);
    }
    void ResetRoundTrip() { roundTrip.Reset(); lastRoundTripObservation = double.NegativeInfinity; }
    // Tick is separate so the same gate transitions can be checked with deterministic time.
    void TickFlow(double now, bool valid) {
        if (!useThreeMovementFlow) return;
        var previousPhase = Flow.State;
        Flow.Tick(now, valid);
        if (previousPhase != Flow.State && Flow.State == ReachMovementFlow.Phase.Measuring) {
            BreakSegment(); lastAccepted = double.NegativeInfinity; movementSampleStart = samples.Count;
            movements.Add(new MovementRecord { movementIndex = Flow.MovementIndex,
                movementId = ReachMovementFlow.Ids[Flow.MovementIndex], startedAt = now - started });
        }
        Recording = Flow.State == ReachMovementFlow.Phase.Measuring && !Flow.IsPaused;
        if (Flow.State == ReachMovementFlow.Phase.Recognizing) Status = valid ? "선택한 손을 2초 동안 확인하고 있어요" : "선택한 손과 머리 위치를 확인해주세요";
        if (Flow.State == ReachMovementFlow.Phase.Preparing) Status = valid ? "동작 준비: " + Math.Ceiling(Flow.Remaining) + "초" : "손·머리 위치 확인 후 준비를 다시 시작해요";
    }
    public void SelectHand(bool right) {
        if (!CanSelectHand) { Status = "Clear the recording before changing hands"; return; }
        source.SelectHand(right); BreakSegment();
        Status = right ? "Right hand selected" : "Left hand selected";
    }
    public void ClearRecording() {
        Recording = false; samples.Clear(); movements.Clear(); quality.Reset(); Flow.Reset(); origin.Clear(); BreakSegment();
        foreach (var trail in trails) Destroy(trail);
        trails.Clear(); if (axes != null) Destroy(axes);
        LastSavedPath = ""; Status = "Cleared. Choose a hand and start again";
    }
    void BreakSegment() { line = null; hasRaw = false; ResetRoundTrip(); }
    void OnObservation(Vector3 wrist, Vector3 knuckle, double now, bool valid) {
        wristDot.SetActive(valid); knuckleDot.SetActive(valid); palmDot.SetActive(valid);
        if (!valid || !ReachPalmSource.Finite(wrist) || !ReachPalmSource.Finite(knuckle)) {
            ObserveQuality(now, false, valid ? "invalidCoordinates" : UnavailableReason);
            wristDot.SetActive(false); knuckleDot.SetActive(false); palmDot.SetActive(false);
            BreakSegment();
            if (IsPaused) Status = "휴식 중 · 좌표와 추적 누락을 기록하지 않아요";
            else if (Recording) Status = "손 추적 누락: 현재 동작을 유지하고 위치 기록만 제외해요";
            return;
        }
        var palm = (wrist + knuckle) * 0.5f;
        wristDot.transform.position = wrist; knuckleDot.transform.position = knuckle; palmDot.transform.position = palm;
        if (!Recording || (useThreeMovementFlow && Flow.State != ReachMovementFlow.Phase.Measuring)) return;
        if (!HeadValid()) { ObserveQuality(now, false, "headUnavailable"); BreakSegment(); Status = "Head tracking unavailable; no samples recorded"; return; }
        // Match the source prototype's abrupt-jump exclusion. Next fresh frame starts a new segment.
        bool jump = hasRaw && now - lastRawTime < 0.15 && Vector3.Distance(lastRaw, palm) > 0.08f;
        bool gap = hasRaw && now - lastRawTime > 0.25;
        lastRaw = palm; lastRawTime = now; hasRaw = true;
        if (jump || gap) { ObserveQuality(now, false, jump ? "positionJump" : "observationDiscontinuity"); line = null; ResetRoundTrip(); Status = "Tracking discontinuity; segment separated"; return; }
        ObserveQuality(now, true, "valid");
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
        var sample = new Sample { time = now - started, position = origin.ToMeasurement(palm), segment = segment, movementIndex = useThreeMovementFlow ? Flow.MovementIndex : -1,
            movementId = useThreeMovementFlow ? ReachMovementFlow.Ids[Flow.MovementIndex] : "freeTrajectory",
            recordingPhase = useThreeMovementFlow ? "measuring" : "freeTrajectory" };
        samples.Add(sample);
        line.positionCount++; line.SetPosition(line.positionCount - 1, origin.ToWorld(sample.position));
        Status = useThreeMovementFlow ? MovementTitle + " · " + samples.Count + "개 관찰점 · " +
            (automaticMovementCompletion ? roundTrip.Guidance : "마쳤다면 ‘이 동작 마치기’") : "Recording (" + samples.Count + " samples)";
        // Same minimum sampling interval as the Swift record wrapper. The final point belongs to the old task.
        if (useThreeMovementFlow && automaticMovementCompletion && now - lastRoundTripObservation >= 0.09) {
            lastRoundTripObservation = now;
            if (roundTrip.Observe(palm, now)) FinishMovement("automaticRoundTrip", now);
        }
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
        if (SessionActive || (samples.Count == 0 && (!useThreeMovementFlow || Flow.State == ReachMovementFlow.Phase.Ready))) { Status = "Stop a non-empty recording before saving"; return; }
        try {
            var folder = Path.Combine(Application.persistentDataPath, source.IsSimulated ? "DemoTrajectories" : "PalmTrajectories");
            Directory.CreateDirectory(folder);
            var report = BuildMeasurementData();
            LastSavedPath = Path.Combine(folder, Guid.NewGuid() + ".json");
            File.WriteAllText(LastSavedPath, JsonUtility.ToJson(report, true));
            Status = "JSON saved"; Debug.Log("[ReachMeasurement] Saved: " + LastSavedPath);
        } catch (Exception e) { Status = "Save failed: " + e.Message; Debug.LogException(e); }
    }
    // One detached typed snapshot for in-app consumers, Inspector and file export.
    // No JSON serialization/deserialization is used to calculate or copy it.
    public Report BuildMeasurementData() {
        double now = Math.Max(0, Time.realtimeSinceStartupAsDouble - started);
        var captured = new List<Sample>(samples.Count);
        foreach (var p in samples) captured.Add(new Sample { time = p.time, position = p.position, segment = p.segment,
            movementIndex = p.movementIndex, movementId = p.movementId, recordingPhase = p.recordingPhase });
        var capturedGaps = new List<ReachTrackingQuality.Gap>();
        foreach (var g in quality.Gaps) capturedGaps.Add(new ReachTrackingQuality.Gap { movementIndex = g.movementIndex, movementId = g.movementId,
            startTime = g.startTime, endTime = g.endTime, duration = g.duration, closedBy = g.closedBy ?? "open", reasons = new List<string>(g.reasons) });
        var capturedRests = new List<ReachTrackingQuality.Rest>();
        foreach (var rest in quality.Rests) {
            bool open = rest.closedBy == null;
            double end = open ? Math.Max(rest.startTime, now) : rest.endTime;
            capturedRests.Add(new ReachTrackingQuality.Rest { movementIndex = rest.movementIndex, movementId = rest.movementId,
                startTime = rest.startTime, endTime = end, duration = Math.Max(0, end - rest.startTime), closedBy = rest.closedBy ?? "open" });
        }
        var capturedMovements = new List<MovementRecord>();
        foreach (var m in movements) {
            bool open = SessionActive && Flow.State == ReachMovementFlow.Phase.Measuring && m == movements[movements.Count - 1];
            capturedMovements.Add(new MovementRecord { movementIndex = m.movementIndex, movementId = m.movementId, startedAt = m.startedAt,
                endedAt = open ? Math.Max(m.startedAt, now) : m.endedAt, sampleCount = open ? samples.Count - movementSampleStart : m.sampleCount,
                manuallyCompleted = m.manuallyCompleted, automaticallyCompleted = m.automaticallyCompleted,
                completionReason = open ? "inProgress" : m.completionReason,
                trackingGapCount = open ? quality.GapCount(m.movementIndex) : m.trackingGapCount,
                missingTrackingSeconds = open ? quality.MissingSeconds(m.movementIndex) : m.missingTrackingSeconds,
                userRestSeconds = open ? quality.RestSeconds(m.movementIndex, now) : m.userRestSeconds });
        }
        var reference = new CoordinateReference { isCaptured = origin != null && origin.IsCaptured,
            originWorld = origin != null ? origin.transform.position : Vector3.zero,
            originRotationUnity = origin != null ? origin.transform.rotation : Quaternion.identity };
        return new Report { schemaVersion = 5,
            kind = useThreeMovementFlow ? "reach-three-movement" : "palm-trajectory-preview",
            isFinalized = !SessionActive && reference.isCaptured,
            coordinateReference = reference,
            rangeSummary = ReachObservedRange.Calculate(captured, useThreeMovementFlow),
            automaticCompletionEnabled = useThreeMovementFlow && automaticMovementCompletion,
            completed = useThreeMovementFlow && Flow.State == ReachMovementFlow.Phase.Completed,
            flowState = useThreeMovementFlow ? Flow.State.ToString() : "freeTrajectory", movements = capturedMovements,
            trackingGaps = capturedGaps, userRests = capturedRests,
            createdAt = DateTime.UtcNow.ToString("O"), hand = source.rightHand ? "right" : "left", simulated = source.IsSimulated,
            originWorld = reference.originWorld, originRotationUnity = reference.originRotationUnity, samples = captured };
    }
    Report CreateReport() => BuildMeasurementData();
    void Update() {
        double now = Time.realtimeSinceStartupAsDouble;
        TickFlow(now, source.IsValid && HeadValid());
        // Capture callback silence as invalid app observations; never fabricate missing 3D positions.
        if (Recording && (!source.IsValid || !HeadValid())) {
            ObserveQuality(now, false, !source.IsValid ? UnavailableReason : "headUnavailable");
            BreakSegment();
        }
        if (!source.IsValid) {
            if (palmDot != null) { wristDot.SetActive(false); knuckleDot.SetActive(false); palmDot.SetActive(false); }
            BreakSegment();
        }
#if UNITY_EDITOR
        var keys = Keyboard.current;
        if (keys != null) {
            if (keys.spaceKey.wasPressedThisFrame) { if (SessionActive) StopRecording(); else StartRecording(); }
            if (keys.pKey.wasPressedThisFrame) { if (IsPaused) ResumeMeasurement(); else PauseMeasurement(); }
            if (keys.nKey.wasPressedThisFrame) CompleteCurrentMovement();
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
                case 7: CompleteCurrentMovement(); break;
                case 8: PauseMeasurement(); break;
                case 9: ResumeMeasurement(); break;
            }
            RC_MeasurementPublishQuality(IsPaused ? 1 : 0, CurrentGapCount, (float)CurrentMissingSeconds, (float)CurrentRestSeconds);
            RC_MeasurementPublishMessage(Status, source.rightHand ? 1 : 0);
            RC_MeasurementPublishFlow(useThreeMovementFlow ? (int)Flow.State : -1, Flow.MovementIndex,
                (int)Math.Ceiling(Flow.Remaining), MovementTitle, MovementGuidance);
            RC_MeasurementPublish(SessionActive ? 1 : (samples.Count > 0 || (useThreeMovementFlow && Flow.State != ReachMovementFlow.Phase.Ready) ? 2 : 0), samples.Count, source.IsValid ? 1 : 0, source.IsSimulated ? 1 : 0);
        }
#endif
    }
    void OnApplicationPause(bool paused) { if (paused && SessionActive) StopRecording(); }
    void OnDisable() {
        if (source != null) source.Observed -= OnObservation;
        if (SessionActive) StopRecording();
        Recording = false;
#if UNITY_VISIONOS && !UNITY_EDITOR
        RC_MeasurementSetActive(0);
#endif
    }
    void OnDestroy() { foreach (var mat in materials) if (mat != null) Destroy(mat); }
}
