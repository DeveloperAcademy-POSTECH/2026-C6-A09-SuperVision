#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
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
            var glow=Resources.Load<Texture2D>("ReachProgress/Glow");Check(glow!=null&&glow.width==500&&glow.height==91,"original Figma asset slot matches 500x91");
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
            using(var panel=new ReachSpatialProgress(host.transform,style)) {
                foreach(var name in new[]{"preparing","measuring","lost","paused","completed"}) {
                    var frame=Read(name);panel.Apply(frame,Matrix4x4.identity);Canvas.ForceUpdateCanvases();
                    Check(panel.Root.activeSelf&&panel.Root.GetComponentsInChildren<Button>(true).Length==0&&panel.Root.GetComponentsInChildren<GraphicRaycaster>(true).Length==0,"read-only panel "+name);
                    var texts=panel.InstructionRoot.GetComponentsInChildren<Text>();
                    Check(Array.Exists(texts,t=>t.name=="Primary instruction"&&t.text==frame.instruction),"full instruction "+name);
                    Check(Array.Exists(panel.Root.GetComponentsInChildren<Text>(),t=>t.text.StartsWith((frame.stage+1)+"/3")),"stage number "+name);
                    var images=panel.Root.GetComponentsInChildren<Image>();int fills=0;
                    foreach(var image in images)if(image.name=="Completed movement slot") {Check(image.fillAmount==(frame.completed[fills]?1:0),"actual completion slot "+name+" "+fills);fills++;}
                    Check(fills==3,"three folder bars "+name);
                    panel.InstructionRoot.SetActive(false);Capture(panel.Root,name+"-slots");
                    panel.InstructionRoot.SetActive(true);panel.Root.SetActive(false);Capture(panel.InstructionRoot,name+"-instruction");panel.Root.SetActive(true);
                    Check(panel.Root.GetComponentsInChildren<Text>().Length>0&&panel.InstructionRoot.GetComponentsInChildren<Button>(true).Length==0,"separate read-only completion and instruction roots");
                }
                panel.Apply(partial,Matrix4x4.identity);
                Check(Array.TrueForAll(panel.Root.GetComponentsInChildren<Image>(),image=>image.name!="Completed movement slot"||image.fillAmount==0),"renderer uses actual completion flags even for a malformed partial bar");
                var p=Read("measuring");panel.Apply(p,Matrix4x4.identity);var original=panel.Root.transform.position;var front=panel.InstructionRoot.transform.position;
                var next=Read("measuring");next.anchor.x+=.2f;next.stage=1;panel.Apply(next,Matrix4x4.identity);
                Check(panel.Root.transform.position!=original&&panel.InstructionRoot.transform.position==front,"only completion panel moves to new path anchor");
                panel.Apply(p,Matrix4x4.identity);
                panel.Root.SetActive(false);panel.Apply(p,Matrix4x4.identity);Check(panel.Root.activeSelf&&panel.Root.transform.position==original,"reactivation applies current full state");
                panel.AvoidOccluding(Vector3.zero,original*2);Check(!panel.Root.activeSelf,"hide instead of covering a known hand/trail point");
                panel.Apply(p,Matrix4x4.identity);panel.AvoidOccluding(Vector3.zero,original*.5f);Check(panel.Root.activeSelf,"near hand in front of panel stays visible");
                style.offset=new Vector3(.1f,.05f,.1f);style.width=.5f;panel.Apply(p,Matrix4x4.identity);
                Check(Mathf.Abs(panel.Root.transform.localScale.x-.001f)<.000001f&&panel.Root.transform.position!=original,"placement and size settings applied");
                p.visible=false;panel.Apply(p,Matrix4x4.identity);Check(!panel.Root.activeSelf&&!panel.InstructionRoot.activeSelf,"space close/recognition hides both panels");
                panel.Dispose();var latest=Read("completed");panel.Apply(latest,Matrix4x4.identity);Check(panel.Root.activeSelf,"late reconstruction needs no old event replay");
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
            Check(live.Root!=null&&live.Root.activeSelf,"actual Swift nested packet drives existing bridge");
            live.Dispose();field.SetValue(bridge,null);bridge.Render(packet);live=(ReachSpatialProgress)field.GetValue(bridge);
            Check(live.Root!=null&&live.Root.activeSelf,"late bridge view rebuild applies cached current snapshot");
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
        var rt=new RenderTexture(1200,800,24);camera.targetTexture=rt;Canvas.ForceUpdateCanvases();camera.Render();
        var previous=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        int bright=0,clipped=0;var pixels=image.GetPixels();
        for(int i=0;i<pixels.Length;i++)if(pixels[i].r>.65f&&pixels[i].g>.65f&&pixels[i].b>.65f) {bright++;int x=i%image.width;if(x<20||x>=image.width-20)clipped++;}
        Check(bright>100,"actual rendered text pixels "+name);
        Check(clipped==0,"long Korean instruction stays within panel "+name);
        File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());
        RenderTexture.active=previous;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(obj);
    }
}
#endif
