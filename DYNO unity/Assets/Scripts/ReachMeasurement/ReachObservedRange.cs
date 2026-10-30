using System;
using System.Collections.Generic;
using UnityEngine;

// Component extrema of actual recorded points, not a fitted surface, volume or clinical joint ROM.
[Serializable]
public sealed class ReachObservedRange
{
    public const int MinimumContinuousSamples = 3;
    public const double MaximumWindowSeconds = 0.4;
    public string label = "관찰된 손의 도달 범위";
    public string policy = "raw accepted-point axis minima/maxima; require 3 adjacent usable points in one movement/segment with strictly increasing times spanning <=0.4s to expose bounds; no sorting, interpolation, percentile clipping, supported-envelope fitting or inferred volume; adequacy is a data gate, not clinical confidence";
    public Range overall;
    public List<Range> perMovement = new List<Range>();
    [Serializable] public class Axis {
        public string name;
        public float minimum, maximum;
        public double width;
    }
    [Serializable] public class Range {
        public int movementIndex;
        public string movementId;
        public string status;
        public string note;
        public int inputCount, usableCount, excludedCount, continuousWindowCount;
        public bool hasBounds, hasCoordinateVariation;
        // Empty when absent/insufficient: avoids exporting fake zero-valued bounds.
        public List<Axis> axes = new List<Axis>();
    }
    public static ReachObservedRange Calculate(IReadOnlyList<ReachMeasurementPreview.Sample> points, bool threeMovement) {
        var result = new ReachObservedRange { overall = CalculateRange(points, threeMovement, -2, "all") };
        if (threeMovement) {
            for (int i = 0; i < 3; i++) result.perMovement.Add(CalculateRange(points, true, i, ReachMovementFlow.Ids[i]));
        } else result.perMovement.Add(CalculateRange(points, false, -1, "freeTrajectory"));
        return result;
    }
    static bool IsUsable(ReachMeasurementPreview.Sample p, bool threeMovement) {
        if (p == null || !ReachPalmSource.Finite(p.position) || double.IsNaN(p.time) || double.IsInfinity(p.time) || p.time < 0 || p.segment <= 0) return false;
        if (!threeMovement) return p.movementIndex == -1 && p.movementId == "freeTrajectory" && p.recordingPhase == "freeTrajectory";
        return p.movementIndex >= 0 && p.movementIndex < 3 && p.movementId == ReachMovementFlow.Ids[p.movementIndex] && p.recordingPhase == "measuring";
    }
    static Range CalculateRange(IReadOnlyList<ReachMeasurementPreview.Sample> points, bool three, int index, string id) {
        var result = new Range { movementIndex = index, movementId = id };
        Vector3 minimum = Vector3.zero, maximum = Vector3.zero;
        ReachMeasurementPreview.Sample a = null, b = null;
        if (points != null) foreach (var p in points) {
            bool belongs = index == -2 || (p != null && p.movementIndex == index);
            if (belongs) result.inputCount++;
            if (!belongs || !IsUsable(p, three)) { a = null; b = null; continue; }
            if (result.usableCount == 0) minimum = maximum = p.position;
            else { minimum = Vector3.Min(minimum, p.position); maximum = Vector3.Max(maximum, p.position); }
            result.usableCount++;
            if (a != null && b != null && a.movementIndex == b.movementIndex && b.movementIndex == p.movementIndex &&
                a.segment == b.segment && b.segment == p.segment && b.time > a.time && p.time > b.time &&
                p.time - a.time <= MaximumWindowSeconds) result.continuousWindowCount++;
            a = b; b = p;
        }
        result.excludedCount = result.inputCount - result.usableCount;
        if (result.usableCount == 0) {
            result.status = result.inputCount == 0 ? "noData" : "noUsableData";
            result.note = "유효 관찰점 없음 · 범위를 계산하지 않음";
        } else if (result.usableCount < MinimumContinuousSamples || result.continuousWindowCount == 0) {
            result.status = result.usableCount < MinimumContinuousSamples ? "insufficientSamples" : "insufficientContinuity";
            result.note = "자료 부족 · 같은 동작/구간의 시간 순서가 있는 연속 3점(0.4초 이내)이 필요함";
        } else {
            result.status = "observedBounds"; result.hasBounds = true;
            result.hasCoordinateVariation = minimum.x != maximum.x || minimum.y != maximum.y || minimum.z != maximum.z;
            result.note = result.hasCoordinateVariation ? "관찰점의 축별 범위이며 내부 도달 가능 공간은 아님" : "정지 위치 관찰 · 폭 0은 도달 불가나 최대 가동범위를 뜻하지 않음";
            string[] names = { "x", "y", "z" };
            for (int i = 0; i < 3; i++) result.axes.Add(new Axis { name = names[i], minimum = minimum[i], maximum = maximum[i], width = (double)maximum[i] - minimum[i] });
        }
        return result;
    }
}
