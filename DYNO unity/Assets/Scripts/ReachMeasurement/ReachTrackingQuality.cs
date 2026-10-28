using System;
using System.Collections.Generic;

// App observation intervals, not inferred hardware failure times or missing 3D positions.
public sealed class ReachTrackingQuality
{
    [Serializable] public class Gap {
        public int movementIndex; public string movementId;
        public double startTime, endTime, duration;
        public List<string> reasons = new List<string>();
        public string closedBy;
    }
    [Serializable] public class Rest {
        public int movementIndex; public string movementId;
        public double startTime, endTime, duration;
        public string closedBy;
    }
    public readonly List<Gap> Gaps = new List<Gap>();
    public readonly List<Rest> Rests = new List<Rest>();
    Gap openGap;
    Rest openRest;
    double lastObservation = double.NegativeInfinity;
    static string Id(int index) => index >= 0 && index < 3 ? ReachMovementFlow.Ids[index] : "freeTrajectory";
    public void Observe(double time, int movement, bool accepted, string reason) {
        if (openRest != null || time < lastObservation) return;
        lastObservation = time;
        if (accepted) { CloseGap("recovered"); return; }
        if (openGap != null && openGap.movementIndex != movement) CloseGap("movementChanged");
        if (openGap == null) {
            openGap = new Gap { movementIndex = movement, movementId = Id(movement), startTime = time, endTime = time };
            Gaps.Add(openGap);
        }
        openGap.endTime = time;
        openGap.duration = Math.Max(0, time - openGap.startTime);
        if (string.IsNullOrEmpty(reason) || reason == "valid") reason = "unknownUnavailable";
        if (!openGap.reasons.Contains(reason)) openGap.reasons.Add(reason);
    }
    public void CloseGap(string cause) { if (openGap != null) openGap.closedBy = cause; openGap = null; }
    public void BeginRest(double time, int movement) {
        if (openRest != null) return;
        CloseGap("userRest");
        openRest = new Rest { movementIndex = movement, movementId = Id(movement), startTime = time, endTime = time };
        Rests.Add(openRest);
    }
    public void EndRest(double time, string cause) {
        if (openRest == null) return;
        openRest.endTime = Math.Max(openRest.startTime, time);
        openRest.duration = openRest.endTime - openRest.startTime;
        openRest.closedBy = cause; openRest = null;
    }
    public int GapCount(int movement) { int count = 0; foreach (var g in Gaps) if (g.movementIndex == movement) count++; return count; }
    public double MissingSeconds(int movement) { double total = 0; foreach (var g in Gaps) if (g.movementIndex == movement) total += g.duration; return total; }
    public double RestSeconds(int movement, double now) {
        double total = 0;
        foreach (var rest in Rests) if (rest.movementIndex == movement)
            total += ReferenceEquals(rest, openRest) ? Math.Max(0, now - rest.startTime) : rest.duration;
        return total;
    }
    public void Reset() { Gaps.Clear(); Rests.Clear(); openGap = null; openRest = null; lastObservation = double.NegativeInfinity; }
}
