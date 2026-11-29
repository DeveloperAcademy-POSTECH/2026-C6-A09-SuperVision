#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
public static class ReachSpatialProgressRenderingChecks {
    static int checks;
    static void Check(bool ok,string name) {if(!ok)throw new Exception(name);checks++;Debug.Log("SPATIAL UI PASS "+name);}
    static ReachSpatialProgressState Read(string name) {
        var value=JsonUtility.FromJson<ReachSpatialProgressState>(File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("REACH_SPATIAL_FIXTURES"),name+".json")));
        value.generatedAt=ReachSpatialProgressInbox.Now;return value;
    }
    public static void Run() {
        try {
            var host=new GameObject("isolated spatial checks");var style=new ReachSpatialProgressStyle();
            var font=Resources.Load<Font>("ReachProgress/NanumGothic-Regular");Check(font!=null,"bundled Hangul font loads");
            font.RequestCharactersInTexture("측정 진행 상태 손 추적 정상 누락 준비 완료",30);
            Check(font.HasCharacter('측')&&font.HasCharacter('손'),"Korean glyphs available");
            var inbox=new ReachSpatialProgressInbox();var current=Read("measuring");var now=current.generatedAt;
            Check(inbox.Receive(current,now),"actual Swift snapshot accepted");
            Check(!inbox.Receive(current,now+.1)&&inbox.Current(now+.1)==current,"duplicate does not invent transition");
            var older=Read("preparing");older.stream=current.stream;older.sequence=current.sequence-1;
            Check(!inbox.Receive(older,now+.1),"out-of-order event cannot roll back stage");
            Check(inbox.Current(now+2.1)==null&&!inbox.Receive(current,now+2.1),"repeated stale packet cannot keep UI alive");
            var gap=Read("paused");gap.stream=current.stream;gap.sequence=current.sequence+20;gap.generatedAt=now+.1;
            Check(inbox.Receive(gap,now+.1)&&inbox.Current(now+.1).state=="paused","missing intermediate packets recover from complete snapshot");
            var reset=Read("preparing");reset.stream="new publication";reset.sequence=1;reset.generatedAt=now+.2;
            Check(inbox.Receive(reset,now+.2),"new publisher current full state restores late UI");
            Check(!inbox.Receive(current,now+.2),"older publisher packet rejected");
            var partial=Read("measuring");partial.stream="partial-invalid";partial.sequence=1;partial.generatedAt=now+.3;partial.bars[partial.stage]=.5f;
            Check(!inbox.Receive(partial,now+.3),"preparation/excursion fractions cannot enter completion slots");
            var invalidMotion=Read("measuring");invalidMotion.stream="invalid-motion";invalidMotion.sequence=1;invalidMotion.generatedAt=now+.4;invalidMotion.motionProgress=float.NaN;
            Check(!inbox.Receive(invalidMotion,now+.4),"non-finite motion progress rejected");
            invalidMotion.motionProgress=1.01f;Check(!inbox.Receive(invalidMotion,now+.4),"motion progress outside unit range rejected");
            using(var panel=new ReachSpatialProgress(host.transform,style)) {
                foreach(var name in new[]{"preparing","measuring","lost","paused","completed"}) {
                    var frame=Read(name); if(name=="preparing")frame.motionProgress=.80f; if(name=="measuring")frame.motionProgress=.48f; panel.Apply(frame,Matrix4x4.identity);Canvas.ForceUpdateCanvases();
                    Check(panel.Root==panel.InstructionRoot&&panel.Root.activeSelf,"one panel only "+name);
                    Check(panel.Root.GetComponentsInChildren<Button>(true).Length==0&&panel.Root.GetComponentsInChildren<GraphicRaycaster>(true).Length==0,"read-only panel "+name);
                    var texts=panel.Root.GetComponentsInChildren<Text>();
                    bool checkedState=frame.state=="startRecognized"||frame.state=="movementCompleted"||frame.state=="completed";
                    Check(checkedState ? panel.Root.transform.Find("Figma checkmark.circle.fill").gameObject.activeSelf : texts.Length==2&&Array.Exists(texts,t=>t.name=="Primary instruction"&&t.text==frame.instruction),"Figma instruction or native check only "+name);
                    Check(panel.Root.transform.Find("Figma hand badge").gameObject.activeSelf && Array.Exists(texts,t=>t.name=="Current hand"&&t.text == frame.handLabel),"measured hand remains visible through confirmation "+name);
                    Check(!Array.Exists(panel.Root.GetComponentsInChildren<Transform>(true),t=>t.name.Contains("Folder")||t.name.Contains("Completed movement slot")),"no folder tabs or old three-slot completion UI "+name);
                    Check(((RectTransform)panel.Root.transform).sizeDelta==new Vector2(500,250),"Figma 500x250 panel "+name);
                    Capture(panel.Root,name+"-instruction");
                }
                var p=Read("measuring");p.motionProgress=.37f;panel.Apply(p,Matrix4x4.identity);var original=panel.Root.transform.position;
                var fill=(RectTransform)panel.Root.transform.Find("Panel progress clip/Panel progress fill");
                var wash=fill.GetComponent<RawImage>();
                var measuredUv=wash.uvRect;
                Check(fill.sizeDelta==new Vector2(500,92.5f) && wash.gameObject.activeSelf && fill.childCount==0,"one continuous feathered background uses the Swift motion progress");
                p.state="trackingLost";panel.Apply(p,Matrix4x4.identity);
                Check(wash.uvRect==measuredUv && fill.sizeDelta.y==92.5f,"tracking loss cannot advance progress locally");
                p.motionProgress=.87f;p.state="preparing";panel.Apply(p,Matrix4x4.identity);
                Check(!fill.gameObject.activeSelf,"the hand hold stays clear even when nearly complete");
                p.motionProgress=0;panel.Apply(p,Matrix4x4.identity);
                p.state="startRecognized";panel.Apply(p,Matrix4x4.identity);
                Check(panel.Root.transform.Find("Figma checkmark.circle.fill").gameObject.activeSelf&&panel.Root.transform.Find("Figma hand badge").gameObject.activeSelf&&!panel.Root.transform.Find("Primary instruction").gameObject.activeSelf,"first recognized packet immediately replaces the instruction with a check, even after zero hold progress");
                var check=(RectTransform)panel.Root.transform.Find("Figma checkmark.circle.fill");
                Check(check.sizeDelta == new Vector2(36,36) && !fill.gameObject.activeSelf,
                    "small recognition check leaves progress empty");
                Capture(panel.Root,"start-recognized");
                p.state="movementCompleted";p.motionProgress=1;panel.Apply(p,Matrix4x4.identity);
                Check(fill.sizeDelta.y == 250 && check.gameObject.activeSelf,"arm completion fills the whole panel");
                var next=Read("preparing");next.handLabel="오른손";panel.Apply(next,Matrix4x4.identity);
                Check(Array.Exists(panel.Root.GetComponentsInChildren<Text>(), t=>t.name=="Current hand" && t.text=="오른손"),
                    "right arm displays its own hand label");
                panel.Root.SetActive(false);panel.Apply(p,Matrix4x4.identity);Check(panel.Root.activeSelf&&panel.Root.transform.position==original,"reactivation applies current full state");
                panel.AvoidOccluding(Vector3.zero,original*2);Check(!panel.Root.activeSelf,"hide instead of covering a known hand/trail point");
                panel.Apply(p,Matrix4x4.identity);panel.AvoidOccluding(Vector3.zero,original*.5f);Check(panel.Root.activeSelf,"near hand in front of panel stays visible");
                style.instructionOffset=new Vector3(.1f,.05f,.1f);style.instructionWidth=.5f;panel.Apply(p,Matrix4x4.identity);
                Check(Mathf.Abs(panel.Root.transform.localScale.x-.001f)<.000001f&&panel.Root.transform.position!=original,"placement and size settings applied");
                var viewer=new GameObject("viewer roll check");
                foreach(var worldPoint in new[] { new Vector3(.25f,.35f,.65f), new Vector3(-.25f,-.35f,.65f), Vector3.up }) {
                    var ball=new ReachUnityPlatformBridge.Point(worldPoint);
                    viewer.transform.rotation=Quaternion.identity;
                    panel.PresentAboveBall(p,ball,Matrix4x4.identity,viewer.transform);
                    var card=panel.Root.transform;
                    var stableRotation=card.rotation;
                    var stablePosition=card.position;
                    var flat = Vector3.ProjectOnPlane(worldPoint, Vector3.up);
                    if (flat.sqrMagnitude < .0001f) flat = new Vector3(p.forward.x,p.forward.y,-p.forward.z);
                    Check(Vector3.Dot(card.forward,flat.normalized)>.999f,"card faces the viewer in yaw above and below eye level");
                    Check(Vector3.Dot(card.up,Vector3.up)>.999f && Mathf.Abs(card.forward.y)<.001f,"card has neither pitch nor roll");
                    Check(Vector3.Distance(card.position,worldPoint+Vector3.up*style.ballInstructionLift)<.0001f,
                        "card follows the ball's height without moving forward or backward");
                    viewer.transform.rotation=Quaternion.Euler(-20,15,55);
                    panel.PresentAboveBall(p,ball,Matrix4x4.identity,viewer.transform);
                    Check(Quaternion.Angle(stableRotation,card.rotation)<.05f && Vector3.Distance(stablePosition,card.position)<.0001f,
                        "headset roll cannot tilt or displace the instruction card");
                }
                UnityEngine.Object.DestroyImmediate(viewer);
                p.visible=false;panel.Apply(p,Matrix4x4.identity);Check(!panel.Root.activeSelf,"space close/recognition hides panel");
                panel.Dispose();panel.Apply(Read("completed"),Matrix4x4.identity);Check(panel.Root.activeSelf,"late reconstruction needs no old event replay");
            }
            // Exercise the actual nested display DTO and bridge's lazy reconstruction path.
            var packet=JsonUtility.FromJson<ReachUnityPlatformBridge.Display>(File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("REACH_SPATIAL_FIXTURES"),"display.json")));
            packet.spatialProgress.generatedAt=ReachSpatialProgressInbox.Now;
            var owner=new GameObject("isolated actual bridge");owner.SetActive(false);var bridge=owner.AddComponent<ReachUnityPlatformBridge>();
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var objects=new GameObject[4];var fields=new[]{"target","palm","start","region"};
            for(int i=0;i<4;i++){objects[i]=new GameObject(fields[i]);typeof(ReachUnityPlatformBridge).GetField(fields[i],flags).SetValue(bridge,objects[i]);}
            bridge.Render(packet);var field=typeof(ReachUnityPlatformBridge).GetField("spatialProgress",flags);
            var live=(ReachSpatialProgress)field.GetValue(bridge);
            Check(live.InstructionRoot!=null&&live.InstructionRoot.activeSelf&&live.Root==live.InstructionRoot,"actual packet shows sole Figma instruction panel");
            var unified=live.InstructionRoot.GetComponentsInChildren<Text>();
            Check(unified.Length==2&&Array.Exists(unified,t=>t.text == packet.spatialProgress.handLabel),"single measured hand badge");
            Check(Array.Exists(unified,t=>t.text==packet.spatialProgress.instruction),"actual Swift instruction shown without extra status");
            var point=packet.guidanceBall;
            Check(live.InstructionRoot.transform.position.y>point.y,"instruction is above guide ball");
            Capture(live.InstructionRoot,"ball-instruction");
            packet.showStartMarker=true;packet.hasStart=true;
            packet.start=new ReachUnityPlatformBridge.Point(new Vector3(.12f,1.1f,.45f));
            bridge.Render(packet);
            var marker=objects[3];
            Check(marker.activeSelf && Vector3.Distance(marker.transform.position,new Vector3(.12f,1.1f,.45f))<.0001f,"fixed return marker uses the saved palm in world space");
            Check(Mathf.Abs(marker.transform.localScale.x-2*packet.radius)<.0001f,"visible return sphere matches the Swift acceptance radius");
            var savedPalm=marker.transform.position;
            var previous=live.InstructionRoot.transform.position;point.x+=.1f;bridge.Render(packet);
            Check(marker.transform.position==savedPalm,"moving the guide leaves the palm start marker fixed");
            packet.showStartMarker=false;bridge.Render(packet);
            Check(!marker.activeSelf,"start marker clears when the next movement has no capture");
            Check(Mathf.Abs(live.InstructionRoot.transform.position.x-previous.x-.1f)<.0001f,"instruction follows guide position without changing measurement state");
            foreach(var state in new[]{"preparing","trackingLost","completed"}) {
                packet.spatialProgress.state=state;packet.spatialProgress.sequence++;packet.spatialProgress.generatedAt=ReachSpatialProgressInbox.Now;
                packet.hasGuidanceBall=false;bridge.Render(packet);
                var texts=live.InstructionRoot.GetComponentsInChildren<Text>();
                Check(live.Root==live.InstructionRoot&&live.Root.activeSelf,"one panel even when ball hidden "+state);
                Check(state=="completed" ? live.Root.transform.Find("Figma checkmark.circle.fill").gameObject.activeSelf : Array.Exists(texts,t=>t.text==packet.spatialProgress.instruction),"Swift remains instruction/check source "+state);
                Check(live.InstructionRoot.GetComponentsInChildren<Button>(true).Length==0,"panel has no measurement controls "+state);
            }
            live.Dispose();field.SetValue(bridge,null);bridge.Render(packet);live=(ReachSpatialProgress)field.GetValue(bridge);
            Check(live.InstructionRoot!=null&&live.InstructionRoot.activeSelf&&live.Root==live.InstructionRoot,"late reconstruction restores only Figma panel");
            live.Dispose();UnityEngine.Object.DestroyImmediate(owner);foreach(var obj in objects)UnityEngine.Object.DestroyImmediate(obj);
            UnityEngine.Object.DestroyImmediate(host);Debug.Log("SPATIAL UI COMPLETE: "+checks+" checks");EditorApplication.Exit(0);
        } catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Capture(GameObject panel,string name) {
        var output=Environment.GetEnvironmentVariable("REACH_SPATIAL_SCREENSHOTS");if(string.IsNullOrEmpty(output))return;
        Directory.CreateDirectory(output);var obj=new GameObject("QA render camera");var camera=obj.AddComponent<Camera>();
        camera.transform.position=panel.transform.position-panel.transform.forward*.75f;camera.transform.rotation=panel.transform.rotation;
        camera.orthographic=true;camera.orthographicSize=.15f;
        camera.nearClipPlane=.01f;camera.farClipPlane=10;camera.fieldOfView=60;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.23f,.25f,.28f);
        var rt=new RenderTexture(1200,800,24);camera.targetTexture=rt;Canvas.ForceUpdateCanvases();
        if(GraphicsSettings.currentRenderPipeline!=null) RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=rt});
        else camera.Render();
        var previous=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());
        int bright=0,clipped=0;var pixels=image.GetPixels();
        for(int i=0;i<pixels.Length;i++)if(pixels[i].r>.65f&&pixels[i].g>.65f&&pixels[i].b>.65f) {bright++;int x=i%image.width;if(x<20||x>=image.width-20)clipped++;}
        Check(bright>100,"actual rendered text pixels "+name);
        Check(clipped==0,"long Korean instruction stays within panel "+name);
        var corner=image.GetPixel(45,125);var background=camera.backgroundColor;
        Check(Vector3.Distance(new Vector3(corner.r,corner.g,corner.b),new Vector3(background.r,background.g,background.b))<.04f,"gradient and glass stay inside rounded panel "+name);
        if(name=="measuring-instruction" || name=="preparing-instruction") {
            var low=image.GetPixel(320,240);var high=image.GetPixel(320,560);
            if(name=="measuring-instruction") {
                var mid=image.GetPixel(320,390);
                Check(low.g>high.g+.08f && mid.g>high.g+.025f && mid.g<low.g-.025f,"camera captures a feathered wash while moving");
            } else Check(Mathf.Abs(low.g-high.g)<.04f,"camera captures clear glass during the hand hold");
        }
        if(name=="start-recognized" || name=="completed-instruction") {
            // Sample inside the center symbol, away from the badge and the glass border.
            int ink=0,white=0;
            for(int y=365;y<435;y++)for(int x=565;x<635;x++) {
                var pixel=image.GetPixel(x,y);
                if(pixel.maxColorComponent<.35f)ink++;
                if(Mathf.Min(pixel.r,pixel.g,pixel.b)>.8f)white++;
            }
            Debug.Log("QA center symbol "+name+" white="+white+" ink="+ink);
            Check(white>900 && ink>125,"camera sees both white disc and dark tick at panel center "+name);
        }
        RenderTexture.active=previous;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(obj);
    }
}
#endif
