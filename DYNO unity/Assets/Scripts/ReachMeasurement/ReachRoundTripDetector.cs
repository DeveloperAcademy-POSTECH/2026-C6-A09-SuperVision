using System;
using System.Collections.Generic;
using UnityEngine;

// Port of ReachMeasure ReachGeometry.swift's RoundTripDetector.
// Stronger continuity policy: a break clears start/peak/began too, never joins two partial trips.
public sealed class ReachRoundTripDetector
{
    public Vector3? StartPoint { get; private set; }
    public float Peak { get; private set; }
    public double Dwell { get; private set; }
    public bool ReturnObserved { get; private set; }
    public float ReturnRadius => Mathf.Clamp(Peak * 0.2f, 0.05f, 0.08f);
    public bool HasExcursion => Peak >= ReturnRadius + 0.02f;
    readonly List<Vector3> initial = new List<Vector3>();
    readonly Queue<float> distances = new Queue<float>();
    double began, previous = double.NegativeInfinity;
    float previousDistance, returnTravel;
    bool hasDistance;
    public const string Policy = "ReachMeasure heuristic: >=0.09s detector sampling; 3 start observations, mean within 0.025m else first; 3-point supported peak; return radius clamp(peak*0.2,0.05,0.08)m; excursion >=radius+0.02m; inward travel >=min(0.025,peak*0.3)m and distance<peak*0.7; 3 inside observations; dwell>=0.6s and >=3s since continuous start; full restart after rest/loss/jump; not clinical or whole-space validation";
    public string Guidance => !StartPoint.HasValue ? "손을 잠깐 두고 동작 출발 위치를 확인해요." : Dwell > 0 ? "좋아요. 잠깐 머물러 주세요." :
        HasExcursion ? "가능한 만큼 움직인 뒤 동작 출발 위치로 돌아오세요." : "가능한 만큼 움직여보세요. 어려우면 ‘이 동작 마치기’를 누르세요.";
    public void Reset() {
        StartPoint = null; Peak = 0; Dwell = 0; ReturnObserved = false;
        initial.Clear(); distances.Clear(); began = 0; previous = double.NegativeInfinity;
        hasDistance = false; previousDistance = 0; returnTravel = 0;
    }
    public bool Observe(Vector3 position, double time) {
        if (!ReachPalmSource.Finite(position) || double.IsNaN(time) || double.IsInfinity(time)) { Reset(); return false; }
        if (!double.IsNegativeInfinity(previous) && (time <= previous || time - previous > 0.4)) Reset();
        double dt = hasDistance ? Math.Min(Math.Max(time - previous, 0), 0.4) : 0;
        previous = time;
        if (!StartPoint.HasValue) {
            if (initial.Count == 0) began = time;
            initial.Add(position);
            if (initial.Count < 3) return false;
            Vector3 mean = Vector3.zero;
            foreach (var p in initial) mean += p;
            mean /= initial.Count;
            bool stable = true;
            foreach (var p in initial) if (Vector3.Distance(p, mean) > 0.025f) stable = false;
            StartPoint = stable ? mean : initial[0]; initial.Clear();
            return false;
        }
        float distance = Vector3.Distance(position, StartPoint.Value);
        if (hasDistance) returnTravel += Mathf.Max(0, previousDistance - distance);
        previousDistance = distance; hasDistance = true;
        distances.Enqueue(distance); if (distances.Count > 3) distances.Dequeue();
        if (distances.Count < 3) return false;
        float minimum = float.PositiveInfinity, maximum = 0;
        foreach (float d in distances) { minimum = Mathf.Min(minimum, d); maximum = Mathf.Max(maximum, d); }
        if (minimum > Peak) { Peak = minimum; returnTravel = 0; ReturnObserved = false; }
        if (!HasExcursion) return false;
        if (returnTravel >= Mathf.Min(0.025f, Peak * 0.3f) && distance < Peak * 0.7f) ReturnObserved = true;
        Dwell = ReturnObserved && maximum <= ReturnRadius ? Dwell + dt : 0;
        return time - began >= 3 && Dwell >= 0.6;
    }
}
