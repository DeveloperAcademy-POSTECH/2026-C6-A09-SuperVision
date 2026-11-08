using System;
// Only the wire fields consumed by the Unity narration controller are needed on the host.
public sealed class ReachSpatialProgressState {
    public string attempt, state, narration, feedbackID, feedbackKind;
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
        var voice = new ReachGuidanceNarration(line => audio += line + " ", () => audio += "stop ", () => finished);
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
        Console.WriteLine("FEEDBACK CHECKS: "+count);
    }
}
