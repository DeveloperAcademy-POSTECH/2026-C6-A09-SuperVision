#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ReachMeasurementVerification
{
    const string Key = "ReachMeasurement.VerifyPlay";
    static double entered;
    public static void VerifyPlayBatch() {
        ReachMeasurementSetup.OpenPreview();
        SessionState.SetBool(Key, true);
        EditorApplication.isPlaying = true;
    }
    [InitializeOnLoadMethod]
    static void Initialize() {
        if (!SessionState.GetBool(Key, false)) return;
        entered = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
    }
    static void Tick() {
        if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup - entered < 2) return;
        EditorApplication.update -= Tick;
        SessionState.SetBool(Key, false);
        try {
            var p = UnityEngine.Object.FindFirstObjectByType<ReachMeasurementPreview>();
            if (p == null) throw new Exception("Preview missing");
            p.ClearRecording();
            p.useThreeMovementFlow = false;
            var publish = typeof(ReachPalmSource).GetMethod("Publish", BindingFlags.Instance | BindingFlags.NonPublic);
            double now = Time.realtimeSinceStartupAsDouble;
            var center = p.head.position + p.head.forward * 0.4f;
            var observe = typeof(ReachMeasurementPreview).GetMethod("OnObservation", BindingFlags.Instance | BindingFlags.NonPublic);
            publish.Invoke(p.source, new object[] { center - Vector3.up * 0.04f, center + Vector3.up * 0.04f, true });
            Action<double, Vector3, bool> submit = (time, c, valid) => observe.Invoke(p,
                new object[] { c - Vector3.up * 0.04f, c + Vector3.up * 0.04f, time, valid });
            submit(now, center, true);
            p.StartRecording();
            Check(p.Recording, "Recording did not start");
            submit(now + 0.04, center, true);
            submit(now + 0.08, center + Vector3.right * 0.01f, true);
            Check(p.SampleCount == 2, "Accepted samples wrong");
            submit(now + 0.12, center, false);
            Check(p.SampleCount == 2, "Invalid sample recorded");
            submit(now + 0.16, center + Vector3.right * 0.015f, true);
            var lines = p.GetComponentsInChildren<LineRenderer>().Where(l => l.name.StartsWith("Observed trajectory")).ToArray();
            Check(lines.Length == 2, "Tracking gap was bridged");
            submit(now + 0.20, center + Vector3.right, true);
            Check(p.SampleCount == 3, "Teleport outlier recorded");
            p.StopRecording();
            submit(now + 0.24, center, true);
            Check(p.SampleCount == 3, "Stopped recording accepted sample");
            bool selected = p.source.rightHand;
            p.SelectHand(!selected);
            Check(p.source.rightHand == selected, "Hand changed without clearing recording");
            p.ClearRecording();
            Check(p.SampleCount == 0 && !p.origin.IsCaptured, "Clear did not reset recording/reference");
            p.SelectHand(!selected);
            Check(p.source.rightHand != selected, "Hand selection failed after clear");
            VerifyFlow(p, publish, observe, center);
            VerifyRestAndQuality(p, publish, observe, center);
            VerifyRoundTrip(p, publish, observe, center);
            VerifyObservedRange(p);
            VerifyFollower();
            Debug.Log("[ReachMeasurement] PLAY VERIFIED: start, samples, gap splitting, outlier rejection, stop, hand lock, clear.");
            EditorApplication.Exit(0);
        } catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void VerifyFlow(ReachMeasurementPreview p, MethodInfo publish, MethodInfo observe, Vector3 center) {
        p.ClearRecording(); p.useThreeMovementFlow = true; p.automaticMovementCompletion = false;
        publish.Invoke(p.source, new object[] { center, center, true });
        p.StartRecording();
        Check(p.Flow.State == ReachMovementFlow.Phase.Recognizing && !p.Recording, "Flow did not enter recognition");
        var tick = typeof(ReachMeasurementPreview).GetMethod("TickFlow", BindingFlags.Instance | BindingFlags.NonPublic);
        double time = Time.realtimeSinceStartupAsDouble;
        Action<bool> step = valid => { time += 0.05; tick.Invoke(p, new object[] { time, valid }); };
        Action<bool> sample = valid => observe.Invoke(p, new object[] { center, center, time + 0.001, valid });
        for (int i = 0; i < 25; i++) { step(true); sample(true); }
        Check(p.SampleCount == 0 && p.Flow.State == ReachMovementFlow.Phase.Recognizing, "Recognition recorded samples");
        step(false);
        for (int i = 0; i < 25; i++) step(true);
        Check(p.Flow.State == ReachMovementFlow.Phase.Recognizing, "Recognition did not reset on loss");
        for (int i = 0; i < 16; i++) step(true);
        Check(p.Flow.State == ReachMovementFlow.Phase.Preparing, "Recognition gate failed");
        p.CompleteCurrentMovement();
        Check(p.Flow.MovementIndex == 0 && p.Flow.State == ReachMovementFlow.Phase.Preparing, "Preparation allowed manual completion");
        for (int i = 0; i < 20; i++) { step(true); sample(true); }
        step(false);
        for (int i = 0; i < 20; i++) step(true);
        Check(p.Flow.State == ReachMovementFlow.Phase.Preparing && p.SampleCount == 0, "Preparation recorded or skipped loss reset");
        for (int i = 0; i < 40; i++) step(true);
        Check(p.Recording && p.Flow.MovementIndex == 0, "First movement did not start");
        sample(true);
        Check(p.SampleCount == 1, "Measuring sample missing");
        int before = p.SampleCount;
        for (int i = 0; i < 80; i++) { step(false); sample(false); }
        Check(p.Flow.State == ReachMovementFlow.Phase.Measuring && p.Flow.MovementIndex == 0 && p.SampleCount == before,
            "Loss advanced/rewound task or recorded invalid samples");
        bool hand = p.source.rightHand;
        p.SelectHand(!hand);
        Check(p.source.rightHand == hand, "Active task changed hand");
        step(true); sample(true);
        p.CompleteCurrentMovement();
        Check(!p.Recording && p.Flow.State == ReachMovementFlow.Phase.Preparing && p.Flow.MovementIndex == 1, "Manual next failed");
        for (int route = 1; route <= 2; route++) {
            before = p.SampleCount; sample(true);
            Check(p.SampleCount == before, "Transition recorded previous task");
            for (int i = 0; i < 60; i++) step(true);
            Check(p.Recording && p.Flow.MovementIndex == route, "Next preparation gate failed");
            sample(true); p.CompleteCurrentMovement();
        }
        Check(p.Flow.State == ReachMovementFlow.Phase.Completed && !p.Recording, "Final task did not complete session");
        var createReport = typeof(ReachMeasurementPreview).GetMethod("CreateReport", BindingFlags.Instance | BindingFlags.NonPublic);
        var report = (ReachMeasurementPreview.Report)createReport.Invoke(p, null);
        Check(report.schemaVersion == 5 && report.completed && report.movements.Count == 3, "Flow report missing summary");
        Check(report.samples.Select(s => s.movementId).Distinct().SequenceEqual(ReachMovementFlow.Ids), "Sample route IDs/order wrong");
        Check(report.movements.All(m => m.manuallyCompleted && m.sampleCount > 0), "Manual completion/counts missing");
        Check(report.samples.First(s => s.movementIndex == 1).segment != report.samples.First(s => s.movementIndex == 0).segment, "Task boundary bridged a line");
        string json = JsonUtility.ToJson(report);
        var decoded = JsonUtility.FromJson<ReachMeasurementPreview.Report>(json);
        Check(decoded.samples.Count == report.samples.Count && decoded.movements[2].movementId == "sagittalArc", "JSON roundtrip failed");
        before = p.SampleCount; sample(true);
        Check(p.SampleCount == before, "Completed session recorded sample");
        p.ClearRecording(); publish.Invoke(p.source, new object[] { center, center, true }); p.StartRecording();
        p.StopRecording();
        Check(p.Flow.State == ReachMovementFlow.Phase.Interrupted && !p.Recording, "Early stop not marked interrupted");
        p.StartRecording(); Check(p.Flow.State == ReachMovementFlow.Phase.Interrupted, "Interrupted session restarted without clear");
        p.ClearRecording();
        Check(p.CanSelectHand && p.Flow.State == ReachMovementFlow.Phase.Ready, "Clear did not unlock setup");
        Debug.Log("[ReachFlow] VERIFIED: recognition/preparation excluded, gates reset, loss retains task, manual order, task segments, JSON, interruption, reset.");
    }
    static void VerifyRestAndQuality(ReachMeasurementPreview p, MethodInfo publish, MethodInfo observe, Vector3 center) {
        // Exact interval accounting without rendering/sensor clock dependence.
        var q = new ReachTrackingQuality();
        q.Observe(1, 0, false, "handOrRequiredJointUnavailable");
        q.Observe(1.4, 0, false, "staleObservation");
        q.Observe(5, 0, true, "valid");
        Check(Math.Abs(q.MissingSeconds(0) - 0.4) < 0.00001 && q.Gaps[0].endTime == 1.4, "Gap extended to recovery");
        Check(q.Gaps[0].reasons.Count == 2, "Gap reasons not retained");
        q.Observe(6, 0, false, "unknownUnavailable");
        q.BeginRest(7, 0); q.Observe(10, 0, false, "unknownUnavailable"); q.EndRest(12, "resumed");
        Check(q.Gaps.Count == 2 && q.Gaps[1].closedBy == "userRest" && q.Gaps[1].duration == 0, "Rest inflated gap time");
        Check(q.RestSeconds(0, 12) == 5, "Rest duration wrong");
        q.Observe(13, 1, false, "headUnavailable"); q.Observe(13.2, 1, false, "headUnavailable"); q.CloseGap("movementCompleted");
        Check(q.GapCount(1) == 1 && Math.Abs(q.MissingSeconds(1) - 0.2) < 0.00001, "Per-task gap summary wrong");
        q.Reset(); Check(q.Gaps.Count == 0 && q.Rests.Count == 0, "Quality reset failed");

        // Actual recorder integration: pauses do not change phase/origin or append points/gaps.
        p.ClearRecording(); p.useThreeMovementFlow = true; p.automaticMovementCompletion = false;
        publish.Invoke(p.source, new object[] { center, center, true }); p.StartRecording();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var tick = typeof(ReachMeasurementPreview).GetMethod("TickFlow", flags);
        var pause = typeof(ReachMeasurementPreview).GetMethod("SetUserPaused", flags);
        var quality = (ReachTrackingQuality)typeof(ReachMeasurementPreview).GetField("quality", flags).GetValue(p);
        double time = Time.realtimeSinceStartupAsDouble;
        Action<bool> step = valid => { time += 0.05; tick.Invoke(p, new object[] { time, valid }); };
        Action<bool> sample = valid => observe.Invoke(p, new object[] { center, center, time + 0.001, valid });
        p.PauseMeasurement();
        Check(!p.IsPaused, "Recognition allowed pause");
        for (int j = 0; j < 20; j++) { step(false); sample(false); }
        Check(quality.Gaps.Count == 0, "Recognition counted as tracking loss");
        for (int j = 0; j < 100; j++) step(true);
        Check(p.Recording, "Rest test did not reach measuring");
        sample(true); int before = p.SampleCount;
        var originPosition = p.origin.transform.position;
        var samples = (System.Collections.Generic.List<ReachMeasurementPreview.Sample>)typeof(ReachMeasurementPreview).GetField("samples", flags).GetValue(p);
        int beforeSegment = samples.Last().segment;
        step(false); sample(false); step(false); sample(false);
        pause.Invoke(p, new object[] { true, time + 0.01 });
        Check(p.IsPaused && !p.Recording && quality.Gaps[0].closedBy == "userRest", "Pause failed to close gap");
        int gaps = quality.Gaps.Count;
        for (int j = 0; j < 50; j++) { step(false); sample(false); }
        p.CompleteCurrentMovement();
        Check(p.SampleCount == before && quality.Gaps.Count == gaps && p.Flow.MovementIndex == 0 && p.IsPaused,
            "Rest recorded data/loss or completed task");
        pause.Invoke(p, new object[] { false, time + 0.02 });
        Check(!p.IsPaused && p.Recording && p.Flow.State == ReachMovementFlow.Phase.Measuring && p.origin.transform.position == originPosition,
            "Resume changed task/reference");
        step(true); sample(true);
        Check(p.SampleCount == before + 1 && samples.Last().segment != beforeSegment, "Rest bridged line segments");
        Check(quality.Rests.Count == 1 && quality.Rests[0].duration > 2, "Rest interval not recorded");
        p.CompleteCurrentMovement();
        var reportMethod = typeof(ReachMeasurementPreview).GetMethod("CreateReport", flags);
        var report = (ReachMeasurementPreview.Report)reportMethod.Invoke(p, null);
        Check(report.movements[0].trackingGapCount == 1 && report.movements[0].userRestSeconds > 2, "Task quality summary missing");
        var decoded = JsonUtility.FromJson<ReachMeasurementPreview.Report>(JsonUtility.ToJson(report));
        Check(decoded.schemaVersion == 5 && decoded.trackingGaps.Count == 1 && decoded.userRests.Count == 1, "Quality JSON roundtrip failed");
        int countAfterMovement = quality.Gaps.Count;
        for (int j = 0; j < 30; j++) { step(false); sample(false); }
        Check(quality.Gaps.Count == countAfterMovement, "Preparation counted as loss");
        for (int j = 0; j < 60; j++) step(true);
        pause.Invoke(p, new object[] { true, time + 0.01 });
        p.StopRecording();
        Check(!p.IsPaused && !p.SessionActive && quality.Rests.Last().closedBy == "sessionEnded", "Stop during rest left open interval");
        p.ClearRecording();
        Check(quality.Gaps.Count == 0 && quality.Rests.Count == 0 && !p.IsPaused, "Clear kept quality/rest state");
        // Combined boolean input must not invent a specific joint-failure reason.
        publish.Invoke(p.source, new object[] { center, center, false });
        Check(p.source.QualityReason == "simulatedUnavailable", "Simulated input misreported as sensor failure");
        publish.Invoke(p.source, new object[] { new Vector3(float.NaN, 0, 0), center, true });
        Check(p.source.QualityReason == "invalidCoordinates" && !p.source.IsValid, "Invalid coordinates not distinguished");
        Debug.Log("[ReachRest] VERIFIED: separate gap/rest intervals, conservative durations, prep/rest exclusion, pause/resume segments, task summaries, JSON, stop/reset.");
    }
    static Vector3[] TripPoints() {
        var points = new System.Collections.Generic.List<Vector3>();
        for (int i = 0; i < 3; i++) points.Add(Vector3.zero);
        for (int i = 1; i <= 16; i++) points.Add(Vector3.right * (i * 0.01f));
        for (int i = 0; i < 4; i++) points.Add(Vector3.right * 0.16f);
        for (int i = 15; i >= 0; i--) points.Add(Vector3.right * (i * 0.01f));
        for (int i = 0; i < 10; i++) points.Add(Vector3.zero);
        return points.ToArray();
    }
    static void VerifyRoundTrip(ReachMeasurementPreview p, MethodInfo publish, MethodInfo observe, Vector3 center) {
        var points = TripPoints();
        var detector = new ReachRoundTripDetector();
        int completed = -1;
        for (int i = 0; i < points.Length; i++) if (detector.Observe(points[i], i * 0.125)) { completed = i; break; }
        Check(completed == 39, "Unity continuous trip differs from Swift reference completion index: " + completed);
        detector.Reset();
        for (int i = 0; i < 120; i++) Check(!detector.Observe(Vector3.zero, i * 0.125), "Stationary hand auto-completed");
        detector.Reset();
        for (int i = 0; i < 120; i++) Check(!detector.Observe(i == 10 ? Vector3.right * 0.2f : Vector3.zero, i * 0.125), "Single spike counted as excursion");
        detector.Reset();
        for (int i = 0; i < 23; i++) Check(!detector.Observe(points[i], i * 0.125), "Outbound-only motion completed");
        Check(detector.HasExcursion, "Test did not reach supported excursion");
        detector.Observe(Vector3.zero, 10); // >0.4s gap resets start, peak, minimum-duration clock.
        Check(detector.Peak == 0 && !detector.StartPoint.HasValue, "Gap retained old peak/start");
        for (int i = 1; i < 30; i++) Check(!detector.Observe(Vector3.zero, 10 + i * 0.125), "Gap joined old outbound to new return");
        detector.Observe(new Vector3(float.NaN,0,0), 15);
        Check(!detector.StartPoint.HasValue && detector.Dwell == 0, "Invalid coordinate kept detector state");
        detector.Reset();
        // Very fast but otherwise complete motion + dwell cannot bypass minimum 3s.
        for (int i = 0; i < points.Length; i++) Check(!detector.Observe(points[i], i * 0.05), "Trip completed before minimum duration");

        p.ClearRecording(); p.useThreeMovementFlow = true; p.automaticMovementCompletion = true;
        publish.Invoke(p.source, new object[] { center, center, true }); p.StartRecording();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var tick = typeof(ReachMeasurementPreview).GetMethod("TickFlow", flags);
        double time = Time.realtimeSinceStartupAsDouble;
        Action<bool> step = valid => { time += 0.05; tick.Invoke(p, new object[] { time, valid }); };
        Action<Vector3, bool> sample = (position, valid) => {
            time += 0.125; tick.Invoke(p, new object[] { time, valid });
            observe.Invoke(p, new object[] { position, position, time, valid });
        };
        for (int i = 0; i < 100; i++) step(true);
        Check(p.Recording, "Auto test never entered measuring");
        var live = (ReachRoundTripDetector)typeof(ReachMeasurementPreview).GetField("roundTrip", flags).GetValue(p);
        for (int i = 0; i < 23; i++) sample(center + points[i], true);
        Check(live.HasExcursion, "Recorder did not observe excursion");
        p.PauseMeasurement();
        Check(live.Peak == 0 && !live.StartPoint.HasValue, "Pause retained partial trip");
        p.ResumeMeasurement();
        for (int i = 0; i < 30; i++) sample(center, true);
        Check(p.Flow.MovementIndex == 0 && p.Recording, "Rest followed by return-only auto-completed");
        // Loss and jump reset the same detector without resetting measurement phase or old samples.
        for (int i = 0; i < 23; i++) sample(center + points[i], true);
        sample(center, false);
        Check(!live.StartPoint.HasValue && live.Peak == 0, "Tracking loss retained partial trip");
        for (int i = 0; i < 30; i++) sample(center, true);
        Check(p.Flow.MovementIndex == 0, "Loss stitched partial trips");
        for (int i = 0; i < 23; i++) sample(center + points[i], true);
        sample(center + Vector3.right * 0.5f, true); // Raw outlier, never fed to detector.
        Check(!live.StartPoint.HasValue && live.Peak == 0, "Position jump retained partial trip");
        for (int i = 0; i < 5; i++) sample(center, true);
        for (int i = 0; i < 120; i++) sample(center, true);
        Check(p.Flow.MovementIndex == 0, "Stationary recovery after jump completed task");
        // Clean full continuous trip completes route 0; last sample is still labelled route 0.
        for (int i = 0; i < points.Length && p.Flow.MovementIndex == 0; i++) sample(center + points[i], true);
        Check(p.Flow.MovementIndex == 1 && !p.Recording, "Continuous trip did not advance to next preparation");
        var reportMethod = typeof(ReachMeasurementPreview).GetMethod("CreateReport", flags);
        var report = (ReachMeasurementPreview.Report)reportMethod.Invoke(p, null);
        Check(report.samples.Last().movementIndex == 0 && report.movements[0].automaticallyCompleted && !report.movements[0].manuallyCompleted,
            "Auto completion lost final sample or reason");
        int count = p.SampleCount;
        for (int i = 0; i < 10; i++) sample(center, true);
        Check(!p.Recording && p.SampleCount == count, "Preparation entered detector/recorder");
        for (int i = 0; i < 60; i++) step(true);
        Check(p.Flow.MovementIndex == 1 && p.Recording, "Second route preparation failed");
        sample(center, true); p.CompleteCurrentMovement(); // manual fallback remains available with auto enabled.
        for (int i = 0; i < 60; i++) step(true);
        for (int i = 0; i < points.Length && p.Flow.State == ReachMovementFlow.Phase.Measuring; i++) sample(center + points[i], true);
        Check(p.Flow.State == ReachMovementFlow.Phase.Completed && !p.Recording, "Last automatic trip did not finish session");
        report = (ReachMeasurementPreview.Report)reportMethod.Invoke(p, null);
        Check(report.schemaVersion == 5 && report.completed && report.automaticCompletionEnabled, "Auto report metadata wrong");
        Check(report.movements.Select(m => m.completionReason).SequenceEqual(new[] { "automaticRoundTrip", "manual", "automaticRoundTrip" }), "Mixed completion reasons wrong");
        var decoded = JsonUtility.FromJson<ReachMeasurementPreview.Report>(JsonUtility.ToJson(report));
        Check(decoded.movements[2].automaticallyCompleted && decoded.roundTripPolicy.Contains("0.6"), "Auto JSON roundtrip failed");
        p.ClearRecording();
        Debug.Log("[ReachRoundTrip] VERIFIED: Swift parity, no stationary/spike/short-trip completion, rest/loss/jump resets, manual fallback, final auto completion, reasons/JSON.");
    }
    static void VerifyObservedRange(ReachMeasurementPreview p) {
        Func<int, int, double, Vector3, ReachMeasurementPreview.Sample> point = (m, segment, time, pos) =>
            new ReachMeasurementPreview.Sample { movementIndex = m, movementId = ReachMovementFlow.Ids[m],
                recordingPhase = "measuring", segment = segment, time = time, position = pos };
        var points = new System.Collections.Generic.List<ReachMeasurementPreview.Sample>();
        Func<ReachObservedRange> calculate = () => ReachObservedRange.Calculate(points, true);
        var result = calculate();
        Check(result.overall.status == "noData" && result.overall.axes.Count == 0 && result.perMovement.Count == 3,
            "Empty range invented zero bounds or omitted movement rows");
        points.Add(point(0, 1, 0, new Vector3(-0.3f, 0.1f, -0.7f)));
        Check(calculate().overall.status == "insufficientSamples", "One point passed adequacy");
        points.Add(point(0, 1, 0.1, new Vector3(0.2f, -0.2f, -0.4f)));
        points.Add(point(0, 1, 0.2, new Vector3(0.1f, 0.5f, 0.1f)));
        result = calculate();
        Check(result.overall.hasBounds && result.overall.continuousWindowCount == 1, "Continuous data lacked bounds");
        var axes = result.overall.axes;
        Check(Math.Abs(axes[0].minimum + 0.3) < 0.00001 && Math.Abs(axes[0].maximum - 0.2) < 0.00001 && Math.Abs(axes[0].width - 0.5) < 0.00001,
            "Signed X extrema/span wrong");
        Check(Math.Abs(axes[1].width - 0.7) < 0.00001 && Math.Abs(axes[2].minimum + 0.7) < 0.00001 && Math.Abs(axes[2].width - 0.8) < 0.00001,
            "Y/Z extrema/span or forward-negative-Z sign wrong");
        for (int i = 0; i < 3; i++) points.Add(point(1, 2, 1 + i * 0.1, Vector3.one));
        result = calculate();
        Check(result.perMovement[0].usableCount == 3 && result.perMovement[1].usableCount == 3 && result.perMovement[2].status == "noData",
            "Movement ranges mixed or missing task pretended measured");
        Check(result.perMovement[1].hasBounds && !result.perMovement[1].hasCoordinateVariation && result.perMovement[1].axes.All(a => a.width == 0),
            "Stationary observed zero confused with absence");
        Check(result.overall.axes[0].maximum == 1 && result.overall.usableCount == 6, "Overall did not include all actual points");
        // A raw accepted endpoint stays an extremum: no supported-envelope fitting or percentile clipping.
        points.Add(point(0, 3, 2, Vector3.right * 2));
        Check(calculate().perMovement[0].axes[0].maximum == 2, "Actual endpoint silently clipped");
        points.Clear();
        for (int i = 0; i < 3; i++) points.Add(point(0, i + 1, i * 0.1, Vector3.zero));
        Check(calculate().overall.status == "insufficientContinuity" && calculate().overall.axes.Count == 0, "Segments bridged adequacy");
        points[1].segment = points[2].segment = 1; points[2].time = 1;
        Check(!calculate().overall.hasBounds, "Sparse observations passed continuity");
        points[2].time = 0.05;
        Check(!calculate().overall.hasBounds, "Nonmonotonic observations sorted into continuity");
        points[2].time = 0.2;
        points.Insert(1, point(0, 1, 0.05, Vector3.one * 100)); points[1].recordingPhase = "rest";
        Check(!calculate().overall.hasBounds && calculate().overall.excludedCount == 1, "Invalid phase bridged continuous window");
        points.RemoveAt(1);
        var invalid = point(0, 1, 0.3, Vector3.one * 100);
        foreach (string phase in new[] { "preparing", "rest", "recognizing" }) {
            invalid.recordingPhase = phase; points.Add(invalid);
            Check(calculate().overall.axes[0].maximum == 0, "Nonmeasurement phase contaminated extrema"); points.RemoveAt(3);
        }
        invalid.recordingPhase = "measuring"; invalid.position = new Vector3(float.NaN, 0, 0); points.Add(invalid);
        Check(calculate().overall.excludedCount == 1 && calculate().overall.usableCount == 3, "NaN included in extrema");
        invalid.position = Vector3.zero; invalid.time = double.PositiveInfinity;
        Check(calculate().overall.excludedCount == 1, "Nonfinite timestamp included");
        invalid.time = -1; Check(calculate().overall.excludedCount == 1, "Negative timestamp included");
        invalid.time = 0.3; invalid.movementId = "wrong";
        Check(calculate().overall.excludedCount == 1, "Wrong movement ID included");
        points.Clear(); points.Add(invalid);
        Check(calculate().overall.status == "noUsableData" && !calculate().overall.hasBounds, "Invalid-only data looked measured");
        points.Clear(); for (int i = 0; i < 3; i++) points.Add(point(i, 1, i * 0.1, Vector3.zero));
        Check(!calculate().overall.hasBounds, "Different movements fabricated continuous support");
        Check(!ReachObservedRange.Calculate(null, true).overall.hasBounds, "Null input invented bounds");

        // Typed consumer and exporter share one detached snapshot; no JSON read required.
        p.ClearRecording(); p.useThreeMovementFlow = false;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var liveSamples = (System.Collections.Generic.List<ReachMeasurementPreview.Sample>)typeof(ReachMeasurementPreview).GetField("samples", flags).GetValue(p);
        var quality = (ReachTrackingQuality)typeof(ReachMeasurementPreview).GetField("quality", flags).GetValue(p);
        p.origin.Capture(p.head);
        for (int i = 0; i < 3; i++) liveSamples.Add(new ReachMeasurementPreview.Sample { time = i * 0.1, position = new Vector3(i * 0.1f, 0, -0.5f),
            movementIndex = -1, movementId = "freeTrajectory", segment = 1, recordingPhase = "freeTrajectory" });
        quality.Observe(1, 0, false, "unknownUnavailable"); quality.CloseGap("test");
        quality.BeginRest(2, 0); quality.EndRest(3, "resumed");
        var report = p.BuildMeasurementData();
        Check(report.rangeSummary.overall.hasBounds && report.schemaVersion == 5 && report.inputContractVersion == 1,
            "Typed builder lacked range or version");
        Check(report.environmentCheck.status == "notPerformed" && !report.environmentCheck.obstacleClearanceVerified &&
            report.coordinateReference.isCaptured && report.coordinateReference.units == "meters" && report.coordinateReference.zPositive == "backward" &&
            report.palmMethod.Contains("midpoint") && report.sampleTimeReference.Contains("monotonic"), "Future input metadata missing");
        report.samples[0].position = Vector3.one * 99;
        report.trackingGaps[0].reasons[0] = "mutated"; report.userRests[0].duration = 99;
        report.rangeSummary.overall.axes[0].maximum = 99;
        var fresh = p.BuildMeasurementData();
        Check(fresh.samples[0].position.x == 0 && fresh.trackingGaps[0].reasons[0] == "unknownUnavailable" && fresh.userRests[0].duration == 1 &&
            fresh.rangeSummary.overall.axes[0].maximum < 1, "Consumer mutated live recorder via snapshot");
        p.SaveJson();
        Check(System.IO.File.Exists(p.LastSavedPath), "JSON export file missing");
        var decoded = JsonUtility.FromJson<ReachMeasurementPreview.Report>(System.IO.File.ReadAllText(p.LastSavedPath));
        Check(decoded.schemaVersion == 5 && decoded.rangeSummary.overall.hasBounds && decoded.rangeSummary.overall.axes[0].maximum == fresh.rangeSummary.overall.axes[0].maximum &&
            decoded.samples.Count == fresh.samples.Count && decoded.samples[0].recordingPhase == "freeTrajectory" && decoded.samples[0].segment == 1 &&
            decoded.hand == fresh.hand && decoded.coordinateReference.originWorld == fresh.coordinateReference.originWorld &&
            decoded.environmentCheck.status == "notPerformed" && decoded.trackingGaps.Count == 1 && decoded.userRests.Count == 1,
            "Saved JSON differs from typed input contract");
        System.IO.File.Delete(p.LastSavedPath); // Only this test's just-created export.
        p.ClearRecording();
        var empty = JsonUtility.FromJson<ReachMeasurementPreview.Report>(JsonUtility.ToJson(p.BuildMeasurementData()));
        Check(empty.rangeSummary.overall.status == "noData" && empty.rangeSummary.overall.axes.Count == 0 && !empty.isFinalized,
            "Empty JSON fabricated measured bounds");
        Debug.Log("[ReachObservedRange] VERIFIED: signed bounds/span, movements, empty/insufficient/stationary, phase/finite/time/segment gates, detached typed snapshots, actual JSON file and metadata; environment notPerformed.");
    }
    static void VerifyFollower() {
        var go = new GameObject("Follower midpoint check");
        go.transform.localScale = Vector3.one * 0.02f;
        var follower = go.AddComponent<HandPoseFollower>();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(HandPoseFollower);
        type.GetField("trackingPoint", flags).SetValue(follower, HandPoseFollower.TrackingPoint.PalmMidpoint);
        type.GetMethod("SetTracking", flags).Invoke(follower, new object[] { true });
        var wrist = new Vector3(1, 1.2f, 2);
        var knuckle = new Vector3(1.04f, 1.28f, 2.02f);
        type.GetMethod("ShowMarkers", flags).Invoke(follower, new object[] { wrist, knuckle });
        var midpoint = (Transform)type.GetField("palmMarker", flags).GetValue(follower);
        Check(Vector3.Distance(midpoint.position, (wrist + knuckle) * 0.5f) < 0.00001f, "Follower midpoint incorrect");
        Check(Mathf.Abs(midpoint.lossyScale.x - 0.022f) < 0.00001f, "Marker inherited small hand scale");
        type.GetMethod("OnHandsUpdated", flags).Invoke(follower, new object[] {
            null, UnityEngine.XR.Hands.XRHandSubsystem.UpdateSuccessFlags.None,
            UnityEngine.XR.Hands.XRHandSubsystem.UpdateType.Dynamic });
        Check(!follower.IsTracked && !midpoint.gameObject.activeInHierarchy, "Lost joints still usable/visible");
        type.GetMethod("SetTracking", flags).Invoke(follower, new object[] { true });
        follower.SelectHand(false);
        Check(!follower.IsTracked, "Hand change kept previous tracking");
        type.GetMethod("SetTracking", flags).Invoke(follower, new object[] { true });
        follower.enabled = false;
        Check(!follower.IsTracked && !midpoint.gameObject.activeInHierarchy, "Disabled follower kept markers/tracking");
        UnityEngine.Object.Destroy(go);
        Debug.Log("[HandFollower] VERIFIED: midpoint, marker scale, joint loss invalidation, hand switch, disable.");
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
#endif
