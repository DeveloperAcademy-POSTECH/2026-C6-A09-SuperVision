#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class RopeTwoStepEditorChecks {
    public static void Run(){
        var root=new GameObject("Rope input integration check");
        try {
            var rope=root.AddComponent<DemoRopeTraverse>();
            var scenery=new GameObject("scenery").transform;scenery.SetParent(root.transform,false);
            var destination=new GameObject("destination").transform;destination.SetParent(scenery,false);
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            void Set(string name,object value)=>typeof(DemoRopeTraverse).GetField(name,flags).SetValue(rope,value);
            Set("scenery",scenery);Set("destination",destination);Set("<Phase>k__BackingField",DemoRopeTraverse.Stage.Climb);
            var renderers=(Renderer[][])typeof(DemoRopeTraverse).GetField("knotRenderers",flags).GetValue(rope);
            for(int i=0;i<renderers.Length;i++)renderers[i]=Array.Empty<Renderer>();
            var hand=new ClimbHandFrame{tracked=true,sourceTime=1,wrist=Vector3.zero,contact=rope.ActiveKnot+Vector3.up*DemoRopeTraverse.Pitch};
            rope.Step(hand,default,1,.02f);
            if(rope.GrippedHand!=0||rope.Ascent!=0||scenery.localPosition!=Vector3.zero)throw new Exception("Two-step acquisition moved scenery");
            for(int i=0;i<20;i++){
                hand.sourceTime+=.02;hand.wrist+=Vector3.down*.02f;hand.contact=rope.ActiveKnot+Vector3.down*.02f;
                rope.Step(hand,default,hand.sourceTime,.02f);
                if(Mathf.Abs(scenery.localPosition.y+rope.Ascent)>.00001f)throw new Exception("Scenery failed to follow earned stroke");
            }
            if(rope.Climbed!=2||Mathf.Abs(rope.Ascent-.4f)>.00001f)throw new Exception("Two-step progress not applied");
            Debug.Log("ROPE_TWO_STEP_EDITOR_PASS acquisition and continuous scenery movement");
        } finally {UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
