#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class RopeTwoStepEditorChecks {
    public static void Run(){
        foreach(int count in new[]{4,6}) foreach(bool bottom in new[]{false,true}) RunCase(bottom,count);
    }
    static void RunCase(bool bottom,int count){
        var root=new GameObject("Rope input integration check");
        try {
            var rope=root.AddComponent<DemoRopeTraverse>();
            var scenery=new GameObject("scenery").transform;scenery.SetParent(root.transform,false);
            var destination=new GameObject("destination").transform;destination.SetParent(scenery,false);
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            void Set(string name,object value)=>typeof(DemoRopeTraverse).GetField(name,flags).SetValue(rope,value);
            Set("<KnotCount>k__BackingField",count);Set("ropeMotor",new RopeClimbMotor(count,DemoRopeTraverse.Pitch));
            float partial=(count-2)*DemoRopeTraverse.Pitch,total=count*DemoRopeTraverse.Pitch;
            Set("scenery",scenery);Set("destination",destination);Set("<Phase>k__BackingField",DemoRopeTraverse.Stage.Climb);
            var renderers=(Renderer[][])typeof(DemoRopeTraverse).GetField("knotRenderers",flags).GetValue(rope);
            for(int i=0;i<renderers.Length;i++)renderers[i]=Array.Empty<Renderer>();
            var hand=new ClimbHandFrame{tracked=true,sourceTime=1,wrist=Vector3.zero,contact=rope.ActiveKnot+Vector3.up*(bottom ? RopeClimbMotor.BottomCenterOffset(DemoRopeTraverse.Pitch) : DemoRopeTraverse.Pitch)};
            rope.Step(hand,default,1,.02f);
            if(rope.GrippedHand!=0||rope.Ascent!=0||scenery.localPosition!=Vector3.zero)throw new Exception("Two-step acquisition moved scenery");
            for(int i=0;i<(count-2)*10;i++){
                hand.sourceTime+=.02;hand.wrist+=Vector3.down*.02f;hand.contact=rope.ActiveKnot+Vector3.down*.02f;
                rope.Step(hand,default,hand.sourceTime,.02f);
                if(Mathf.Abs(scenery.localPosition.y+rope.Ascent)>.00001f)throw new Exception("Scenery failed to follow earned stroke");
                if(i==11){
                    float earned=rope.Ascent;
                    for(int n=0;n<10;n++){
                        var offset=Vector3.up*(n<5?.02f:-.02f);
                        hand.sourceTime+=.02;hand.wrist+=offset;hand.contact+=offset;
                        rope.Step(hand,default,hand.sourceTime,.02f);
                        if(rope.GrippedHand!=0||Mathf.Abs(rope.Ascent-earned)>.00001f||Mathf.Abs(scenery.localPosition.y+earned)>.00001f)
                            throw new Exception("Relaxing/repeating a partial pull changed earned scenery height or released grip");
                    }
                }
            }
            if(rope.GrippedHand!=0||rope.Climbed!=count-2||Mathf.Abs(rope.Ascent-partial)>.00001f)throw new Exception("Long stroke progress not applied");
            // Hand off to the newly grabbable top piece, then enter the next course.
            var supportingHand = hand;
            var main=new GameObject("main").transform;main.SetParent(destination,false);
            Set("mainFrame",main);
            Set("<MainRun>k__BackingField",main.gameObject.AddComponent<ExperimentalClimbRun>());
            var top=(Vector3)typeof(DemoRopeTraverse).GetMethod("KnotPoint",flags).Invoke(rope,new object[]{count+1});
            hand.sourceTime+=.02;hand.contact=top;
            supportingHand.sourceTime = hand.sourceTime;
            rope.Step(supportingHand,hand,hand.sourceTime,.02f);
            if(rope.GrippedHand!=1||Mathf.Abs(rope.Ascent-partial)>.00001f)throw new Exception("Top acquisition failed or moved scenery");
            for(int i=0;i<20;i++) {
                hand.sourceTime+=.02;hand.wrist+=Vector3.down*.02f;hand.contact=rope.ActiveKnot+Vector3.down*.02f;
                supportingHand.sourceTime = hand.sourceTime;
                supportingHand.contact += Vector3.down*.02f;
                rope.Step(supportingHand,hand,hand.sourceTime,.02f);
                if(i<19 && (rope.GrippedHand!=1 || Mathf.Abs(rope.Ascent-partial-(i+1)*.02f)>.00001f))
                    throw new Exception("Lower hand interrupted upper hand pull");
            }
            if(rope.Phase!=DemoRopeTraverse.Stage.Main||rope.GrippedHand>=0||Mathf.Abs(rope.Ascent-total)>.00001f||Mathf.Abs(scenery.localPosition.y+total)>.00001f||main.parent!=root.transform)
                throw new Exception("Top pull did not finish at the existing next-course position");
            Debug.Log($"ROPE_TOP_EDITOR_PASS count={count} next course transition and exact {total}m ascent");
            Debug.Log("ROPE_TWO_STEP_EDITOR_PASS bottom="+bottom+" count="+count+" acquisition, partial movement/relaxation and no duplicate credit");
        } finally {UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
