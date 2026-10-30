using System;

// State transitions only. Sensor input, drawing and file IO stay in the existing preview.
public sealed class ReachMovementFlow
{
    public enum Phase { Ready = 0, Recognizing = 1, Preparing = 2, Measuring = 3, Completed = 4, Interrupted = 5 }
    public Phase State { get; private set; }
    public int MovementIndex { get; private set; }
    public bool IsPaused { get; private set; }
    public bool Active => State == Phase.Recognizing || State == Phase.Preparing || State == Phase.Measuring;
    public float Remaining => (float)Math.Max(0, (State == Phase.Recognizing ? 2 : 3) - validSeconds);
    double validSeconds, previous;
    // Order and text match ReachMeasure/ReachGeometry.swift's three-plane routes.
    public static readonly string[] Ids = { "horizontalSweep", "frontalArc", "sagittalArc" };
    public static readonly string[] Titles = { "수평으로 크게 쓸기", "정면에서 큰 호 그리기", "위에서 정면 아래로 내리기" };
    public static readonly string[] Instructions = {
        "팔 쪽 옆에서 시작해 몸 앞을 지나 반대쪽으로 크게 쓸어보세요. 가능한 높이에서 팔을 자연스럽게 뻗어요.",
        "팔 쪽 옆에서 위로 올리고 반대쪽으로 큰 호를 그려보세요. 머리 위가 어렵다면 닿는 높이까지만 움직여요.",
        "가능한 높은 곳에서 시작해 정면 앞으로 뻗으며 아래로 내려보세요. 다리와 의자는 피해요." };
    public static readonly string[] Preparations = {
        "측정하는 팔 쪽 옆의 편한 높이에서 시작해요. 반대쪽까지 꼭 도달할 필요는 없어요.",
        "팔 쪽 옆에서 시작해요. 위를 지나 반대쪽으로 향하는 모양만 참고하고 가능한 만큼 움직여요.",
        "손을 가능한 높은 곳에 편하게 두고 시작해요. 머리 위까지 올릴 필요는 없어요." };
    public void Start(double now) { Reset(); previous = now; State = Phase.Recognizing; }
    public void Tick(double now, bool inputValid) {
        double dt = Math.Min(0.1, Math.Max(0, now - previous)); previous = now;
        if (State != Phase.Recognizing && State != Phase.Preparing) return;
        // Invalid input resets non-recording gates; it never advances/rewinds a measuring task.
        validSeconds = inputValid ? validSeconds + dt : 0;
        double required = State == Phase.Recognizing ? 2 : 3;
        if (validSeconds + 0.000001 < required) return;
        State = State == Phase.Recognizing ? Phase.Preparing : Phase.Measuring;
        validSeconds = 0;
    }
    public bool CompleteMovement() {
        if (State != Phase.Measuring || IsPaused) return false;
        if (MovementIndex == 2) State = Phase.Completed;
        else { MovementIndex++; State = Phase.Preparing; }
        validSeconds = 0; return true;
    }
    public bool Pause() { if (State != Phase.Measuring || IsPaused) return false; IsPaused = true; return true; }
    public bool Resume() { if (!IsPaused || State != Phase.Measuring) return false; IsPaused = false; return true; }
    public void Interrupt() { if (Active) State = Phase.Interrupted; IsPaused = false; }
    public void Reset() { State = Phase.Ready; IsPaused = false; MovementIndex = 0; validSeconds = 0; previous = 0; }
}
