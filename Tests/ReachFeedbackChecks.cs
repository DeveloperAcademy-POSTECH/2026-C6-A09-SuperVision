using System;
// Only the wire fields consumed by the Unity narration controller are needed on the host.
public sealed class ReachSpatialProgressState {
    public string attempt, state, narration, narrationClip, feedbackID, feedbackKind;
    public bool visible, remindsReturn;
    public int stage;
}
public static class ReachFeedbackChecks {
    static int count;
    static void Check(bool value,string name) {if(!value)throw new Exception(name);count++;Console.WriteLine("PASS "+name);}
    public static void Main() {
        var gate=new ReachFeedbackGate();
        bool Observe(long sequence,string id,string kind="startRecognized",bool visible=true,double age=0,string attempt="a",string stream="s") => gate.Observe(stream,attempt,sequence,100-age,id,kind,visible,100);
        Check(!Observe(1,""),"initial empty snapshot baselines silently");
        Check(Observe(2,"a/0/start"),"new start check sounds once");
        Check(!Observe(2,"a/0/start"),"duplicate packet cannot sound");
        Check(!Observe(3,"a/0/start"),"repeated milestone with newer packet cannot sound");
        Check(!Observe(1,"a/0/end","movementCompleted"),"older packet cannot invent completion sound");
        Check(Observe(4,"a/0/end","movementCompleted"),"actual completion sounds");
        Check(!Observe(5,"a/0/start"),"tracking recovery cannot replay earlier start");
        Check(!Observe(6,""),"empty IDs never sound");
        Check(!Observe(7,"a/1/hidden","startRecognized",false),"hidden state remains silent");
        Check(!Observe(8,"a/1/hidden"),"late visibility never replays hidden milestone");
        Check(!Observe(9,"a/1/old","startRecognized",true,1),"delayed milestone restores visuals without stale audio");
        Check(!Observe(10,"a/1/old"),"fresh retransmission cannot replay delayed milestone");
        Check(!Observe(11,"a/1/invalid","unknown"),"unknown cue kind rejected");
        Check(Observe(12,"a/1/start"),"next movement has independent cue");
        Check(!Observe(13,"a/1/start"),"panel reconstruction shares same guard");
        Check(!Observe(1,"b/0/start","startRecognized",true,0,"b"),"late subscriber to new attempt is silent");
        Check(Observe(2,"b/0/end","movementCompleted",true,0,"b"),"new attempt's following milestone sounds");
        var late=new ReachFeedbackGate();
        Check(!late.Observe("s","a",100,100,"a/2/end","movementCompleted",true,100),"late renderer creation never replays existing completed check");
        Check(!late.Observe("s","a",101,double.NaN,"bad","movementCompleted",true,100),"non-finite generation rejected");
        Check(!late.Observe("s","a",102,97,"bad","movementCompleted",true,100),"stale packet rejected");
        var stages = new ReachFeedbackGate();
        stages.Observe("stream","plane",1,100,"","",true,100);
        Check(stages.Observe("stream","plane",2,100,"p/capture","recognition",true,100),"first check sounds at palm capture");
        Check(!stages.Observe("stream","plane",3,100,"p/capture","recognition",true,100),"capture chime does not repeat");
        Check(stages.Observe("stream","plane",4,100,"p/go","startRecognized",true,100),"departure has a separate cue after speech");
        Check(stages.Observe("stream","plane",5,100,"p/end","movementCompleted",true,100),"return check plays completion cue");
        string audio = "";
        bool finished = false;
        var voice = new ReachGuidanceNarration((_, line) => audio += line + " ", () => audio += "stop ", () => finished);
        var frame = new ReachSpatialProgressState { attempt = "first", visible = true, stage = 0, state = "preparing", narration = "prepare" };
        voice.Present(frame, 1); voice.Present(frame, 1.1);
        var checks = new ReachFeedbackGate();
        checks.Observe("s","first",1,1,"","",true,1);
        frame.feedbackID = "first/hold"; frame.feedbackKind = "recognition";
        frame.state = "startRecognized"; frame.narration = "";
        voice.Present(frame, 2);
        if (checks.Observe("s","first",2,2,frame.feedbackID,frame.feedbackKind,true,2)) audio += "chime ";
        frame.state = "movementInstruction"; frame.narration = "direction";
        voice.Present(frame, 2.05);
        Check(audio == "prepare stop chime ", "successful hold cuts off unfinished preparation before the chime");
        voice.Present(frame, 2.21); voice.Present(frame, 2.5);
        Check(audio == "prepare stop chime direction " && voice.CompletedCue == 1, "direction follows the earcon once and is not yet acknowledged");
        finished = true; voice.Present(frame, 3);
        Check(voice.CompletedCue == 2 && voice.Attempt == "first", "only finished movement speech releases the guide");
        frame.state = "returning"; frame.narration = "return"; frame.remindsReturn = true;
        voice.Present(frame, 20); voice.Present(frame, 21); voice.Present(null, 22); voice.Present(frame, 23);
        Check(audio == "prepare stop chime direction return stop ", "one reminder per plane even across a missed display interval");
        frame.state = "movementCompleted"; frame.narration = ""; voice.Present(frame, 24);
        frame.attempt = "retake"; frame.feedbackKind = frame.feedbackID = ""; frame.state = "preparing"; frame.narration = "prepare";
        voice.Present(frame, 25);
        Check(voice.CompletedCue == -1 && audio.EndsWith("prepare "), "a retake cannot inherit an old audio acknowledgement");

        audio = "";
        finished = false;
        var clips = new System.Collections.Generic.List<string>();
        var sweep = new ReachGuidanceNarration((clip, line) => { clips.Add(clip); audio += line + " "; }, () => audio += "stop ", () => finished);
        frame = new ReachSpatialProgressState { attempt = "left", visible = true, state = "preparing", narration = "reach", narrationClip = "left-hand" };
        sweep.Present(frame, 30); sweep.Present(frame, 31);
        Check(audio == "reach " && sweep.CompletedCue == -1, "continuous placement waits for the spoken cue to finish");
        finished = true; sweep.Present(frame, 32);
        Check(sweep.CompletedCue == 1, "completed placement cue releases continuous hold observation");
        frame.feedbackID = "left/hold"; frame.feedbackKind = "recognition";
        frame.state = "movementInstruction"; frame.narration = "comfort"; frame.narrationClip = "movement";
        finished = false;
        sweep.Present(frame, 33); sweep.Present(frame, 34);
        Check(audio == "reach stop comfort " && sweep.CompletedCue == 1, "continuous movement cue plays during the pre-travel instruction");
        sweep.Present(frame, 35);
        finished = true; sweep.Present(frame, 36);
        Check(sweep.CompletedCue == 2, "only finished comfort speech acknowledges continuous travel");
        frame.state = "measuring"; frame.narration = ""; sweep.Present(frame, 37);
        frame.state = "returning"; sweep.Present(frame, 38);
        Check(audio == "reach stop comfort ", "continuous movement cue does not replay during travel");
        frame.attempt = "right"; frame.feedbackID = frame.feedbackKind = ""; frame.state = "preparing"; frame.narration = "reach"; frame.narrationClip = "right-hand";
        finished = false; sweep.Present(frame, 39);
        Check(sweep.CompletedCue == -1 && audio.EndsWith("comfort reach "), "the other arm starts with a new placement cue");
        var retryGate = new ReachFeedbackGate();
        Check(retryGate.Observe("s", "retry", 1, 40, "retry/once", "sweepRetry", true, 40), "a retry sounds at the first fresh frame for its new attempt");
        Check(!retryGate.Observe("s", "retry", 2, 40.1, "retry/once", "sweepRetry", true, 40.1), "a repeated retry frame cannot play the spatial cue twice");
        audio = "";
        frame.attempt = "retry"; frame.state = "sweepRetry"; frame.narration = "retry"; frame.narrationClip = "retry";
        sweep.Present(frame, 40); sweep.Present(frame, 40.2);
        Check(audio == "stop ", "retry waits for the confirmation sound before starting speech");
        sweep.Present(frame, 40.31);
        Check(audio == "stop retry " && sweep.CompletedCue == -1, "retry narration starts while the replacement attempt is waiting");
        finished = true; sweep.Present(frame, 41.5);
        Check(sweep.CompletedCue == 0, "retry and placement use separate acknowledgements");
        Check(string.Join(",", clips) == "left-hand,movement,right-hand,retry",
            "the playback controller forwards stable clip IDs independently of fallback text");
        Console.WriteLine("FEEDBACK CHECKS: "+count);
    }
}
