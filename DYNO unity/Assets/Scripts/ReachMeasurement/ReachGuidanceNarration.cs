using System;

// Unity's presentation loop calls this before playing the spatial feedback for a frame.
// Acknowledgements travel with the attempt ID so a retake cannot inherit an old cue.
public sealed class ReachGuidanceNarration {
    readonly Action<string, string> speak;
    readonly Action stop;
    readonly Func<bool> finished;
    public string Attempt { get; private set; }
    public int CompletedCue { get; private set; } = -1;
    int activeCue = -1;
    int remindedStage = -1;
    bool speakingReminder;
    string recognition;
    double nextSpeechAt;

    public ReachGuidanceNarration(Action<string, string> speak, Action stop, Func<bool> finished) {
        this.speak = speak; this.stop = stop; this.finished = finished;
    }
    public void Suspend() {
        if (activeCue >= 0 || speakingReminder) stop();
        activeCue = -1; speakingReminder = false;
    }
    void Clear() {
        Suspend();
        Attempt = null; CompletedCue = -1; activeCue = -1; remindedStage = -1;
        recognition = null; nextSpeechAt = 0;
    }
    public void Present(ReachSpatialProgressState state, double now) {
        if (state == null || !state.visible || state.state == "interrupted" || state.state == "completed") {
            Suspend();
            return;
        }
        if (Attempt != state.attempt) {
            Clear(); Attempt = state.attempt;
            if (state.state == "sweepRetry") nextSpeechAt = now + 0.30;
        }
        if (state.state == "paused") {
            Suspend();
            return;
        }
        const int preparing = 1;
        if (state.feedbackKind == "recognition" && !string.IsNullOrEmpty(state.feedbackID) && recognition != state.feedbackID) {
            stop(); activeCue = -1;
            recognition = state.feedbackID;
            CompletedCue = Math.Max(CompletedCue, preparing);
            nextSpeechAt = now + 0.20; // recognition earcon length
        }
        if (activeCue >= 0 && finished()) {
            CompletedCue = Math.Max(CompletedCue, activeCue);
            activeCue = -1;
        }
        if (state.state == "movementCompleted") {
            if (speakingReminder) Suspend();
            return;
        }
        if (string.IsNullOrEmpty(state.narration) || now < nextSpeechAt) return;
        if (state.state == "returning" && state.remindsReturn) {
            if (remindedStage != state.stage) { speak(state.narrationClip, state.narration); remindedStage = state.stage; speakingReminder = true; }
            return;
        }
        int cue;
        switch (state.state) {
            case "sweepRetry": cue = 0; break;
            case "preparing": cue = preparing; break;
            case "movementInstruction": cue = preparing + 1; break;
            default: return;
        }
        if (activeCue < 0 && cue > CompletedCue) { speak(state.narrationClip, state.narration); activeCue = cue; }
    }
}
