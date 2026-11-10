#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Hands;
using SuperVision.VirtualGloves;

// Runs in an isolated preview scene; never edits or saves the user's scene/prefabs.
[InitializeOnLoad]
public static class StableGlovePoseChecks
{
    const string Ticket = "/private/tmp/dyno-stable-glove-check.request";
    const string Report = "/private/tmp/dyno-stable-glove-check.txt";
    static readonly StringBuilder log = new StringBuilder();
    static StableGlovePoseChecks() { EditorApplication.delayCall += RunRequested; }
    static void RunRequested()
    {
        if (!File.Exists(Ticket)) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
        { EditorApplication.delayCall += RunRequested; return; }
        File.Delete(Ticket); Run();
    }
    [MenuItem("Tools/Virtual Gloves/Verify Stable Tracking")]
    public static void Run()
    {
        log.Clear();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            foreach (string side in new[] { "Left", "Right" })
                foreach (float size in new[] { .8f, 1f, 1.2f }) Verify(scene, side, size);
            log.AppendLine("PASS: both prefabs, three hand sizes, rest/fist/spread/pinch, duplicate samples, fixed lengths, position jitter, stale/lost recovery, source isolation, materials.");
        }
        catch (Exception e) { log.AppendLine("FAIL: " + e); }
        finally { EditorSceneManager.ClosePreviewScene(scene); File.WriteAllText(Report, log.ToString()); }
        Debug.Log(log.ToString());
    }
    static void Verify(UnityEngine.SceneManagement.Scene scene, string side, float size)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO " + side + " Glove Tracking.prefab");
        Check(prefab != null, "Prefab exists: " + side);
        var source = new GameObject("Reference"); source.SetActive(false);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(source, scene);
        var reference = UnityEngine.Object.Instantiate(prefab, source.transform, false);
        var refs = reference.GetComponentInChildren<XRHandSkeletonDriver>(true).jointTransformReferences.Where(x=>x.jointTransform != null).ToArray();
        var refWrist = refs.First(x=>x.xrHandJointID == XRHandJointID.Wrist).jointTransform;
        var restRot = refs.Select(x=>x.jointTransform.localRotation).ToArray();
        var host = new GameObject("Visual");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host, scene);
        var rig = host.AddComponent<VirtualGloveRig>();
        var material = reference.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterial;
        rig.Initialize(prefab, material, Color.white);
        var dst = rig.GetComponentInChildren<XRHandSkeletonDriver>(true).jointTransformReferences.Where(x=>x.jointTransform != null).ToArray();
        var restPositions = dst.Select(x=>x.jointTransform.localPosition).ToArray();
        var wrist = dst.First(x=>x.xrHandJointID == XRHandJointID.Wrist).jointTransform;
        var skins = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Check(skins.Length > 0 && skins[0].sharedMaterials.Length == 4, "Four original materials");
        var solver = typeof(VirtualGloveRig).GetField("stablePose",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(rig);
        Func<bool> calibrated = ()=> (bool)solver.GetType().GetProperty("SizeCalibrated").GetValue(solver);
        Func<float> visualSize = ()=> (float)solver.GetType().GetProperty("VisualSize").GetValue(solver);
        var pose = Snapshot(refs, 1);
        rig.Apply(pose, 1); Check(rig.Visible, "Rest visible without palm");
        var dstIndex = dst.First(x => x.xrHandJointID == XRHandJointID.IndexProximal).jointTransform;
        var dstMiddle = dst.First(x => x.xrHandJointID == XRHandJointID.MiddleProximal).jointTransform;
        var dstRing = dst.First(x => x.xrHandJointID == XRHandJointID.RingProximal).jointTransform;
        var dstLittle = dst.First(x => x.xrHandJointID == XRHandJointID.LittleProximal).jointTransform;
        var refIndex = refs.First(x => x.xrHandJointID == XRHandJointID.IndexProximal).jointTransform;
        var refMiddle = refs.First(x => x.xrHandJointID == XRHandJointID.MiddleProximal).jointTransform;
        var refRing = refs.First(x => x.xrHandJointID == XRHandJointID.RingProximal).jointTransform;
        var refLittle = refs.First(x => x.xrHandJointID == XRHandJointID.LittleProximal).jointTransform;
        Check(Vector3.Distance(dstIndex.position, dstMiddle.position) < Vector3.Distance(refIndex.position, refMiddle.position), "Index/middle gap reduced");
        Check(Vector3.Distance(dstRing.position, dstLittle.position) > Vector3.Distance(refRing.position, refLittle.position), "Ring/little gap increased");
        restPositions = dst.Select(x=>x.jointTransform.localPosition).ToArray();
        for (int i=0;i<40;i++) rig.Apply(pose,1);
        Check(!calibrated(), "Duplicate sample cannot advance calibration");
        refWrist.localScale *= size;
        refWrist.position += new Vector3(.12f,.07f,-.03f);
        refWrist.rotation = Quaternion.Euler(20,-15,30) * refWrist.rotation;
        double now = 2;
        for (int f=0;f<180;f++) { now += 1.0/60; pose=Snapshot(refs,now); rig.Apply(pose,now); }
        Check(calibrated() && Mathf.Abs(visualSize()-size)<.001f, "Bounded size calibration " + size + " got " + visualSize());
        foreach (string gesture in new[] { "rest", "fist", "spread", "pinch" })
        {
            for(int i=0;i<refs.Length;i++)
            {
                var b=refs[i]; b.jointTransform.localRotation=restRot[i];
                if(b.xrHandJointID==XRHandJointID.Wrist) continue;
                string n=b.xrHandJointID.ToString();
                bool finger=n.Contains("Proximal")||n.Contains("Intermediate")||n.Contains("Distal");
                float angle=gesture=="fist" && finger ? 65 : gesture=="pinch" && finger && (n.StartsWith("Index")||n.StartsWith("Thumb")) ? 45 : 0;
                b.jointTransform.localRotation=restRot[i]*Quaternion.Euler(angle,0,gesture=="spread"&&n.Contains("Proximal")?12:0);
            }
            now+=.02; pose=Snapshot(refs,now); rig.Apply(pose,now); Check(rig.Visible,"Gesture visible");
            for(int i=0;i<dst.Length;i++)
            {
                var b=dst[i]; if(b.xrHandJointID==XRHandJointID.Wrist) continue;
                Check(Vector3.Distance(b.jointTransform.localPosition,restPositions[i])<.000001f,"Segment length preserved");
                if(pose.TryGetJoint(b.xrHandJointID.ToIndex(),out var p)) Check(Quaternion.Angle(b.jointTransform.rotation,p.rotation)<.08f,"Joint rotation follows");
            }
            pose.TryGetJoint(XRHandJointID.Wrist.ToIndex(),out var wristPose);
            Check(Vector3.Distance(wrist.position,wristPose.position)<.000001f,"Wrist exact");
            foreach(var skin in skins)
            {
                var mesh=new Mesh(); skin.BakeMesh(mesh);
                Check(mesh.vertexCount==skin.sharedMesh.vertexCount,"Vertex count unchanged");
                foreach(var v in mesh.vertices) Check(float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z),"Finite baked geometry");
                log.AppendLine(side+" size="+size+" "+gesture+" vertices="+mesh.vertexCount+" bounds="+mesh.bounds.size);
                if (size == 1 && (gesture == "rest" || gesture == "fist")) RenderPreview(mesh, skin, wrist, dst, side + "-" + gesture);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
        var before=dst.Select(x=>x.jointTransform.position).ToArray();
        var jitter=new GlovePose(); now+=.01; jitter.Reset(true,now);
        foreach(var b in refs) if(pose.TryGetJoint(b.xrHandJointID.ToIndex(),out var p))
        {
            if(b.xrHandJointID!=XRHandJointID.Wrist) p.position+=new Vector3(.025f,-.02f,.015f);
            jitter.SetJoint(b.xrHandJointID.ToIndex(),p);
        }
        rig.Apply(jitter,now);
        for(int i=0;i<dst.Length;i++) Check(Vector3.Distance(before[i],dst[i].jointTransform.position)<.00002f,"Position jitter does not stretch mesh");
        var missing=new GlovePose(); missing.Reset(true,now); rig.Apply(missing,now); Check(!rig.Visible,"Incomplete hidden");
        rig.Apply(jitter,now+.2); Check(!rig.Visible,"Stale hidden");
        rig.Apply(jitter,now); Check(rig.Visible,"Recovery visible");
        missing.Reset(false,now); rig.Apply(missing,now); Check(!rig.Visible,"Loss hidden");
        var raw=Snapshot(refs,now); var rawPositions=refs.Select(b=>b.jointTransform.position).ToArray(); rig.Apply(raw,now);
        for(int i=0;i<refs.Length;i++) if(raw.TryGetJoint(refs[i].xrHandJointID.ToIndex(),out var p)) Check(p.position==rawPositions[i],"Source unchanged");
        UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(source);
    }
    static void RenderPreview(Mesh baked, SkinnedMeshRenderer skin, Transform wrist, JointToTransformReference[] bones, string name)
    {
        var preview = new PreviewRenderUtility();
        Mesh mesh = UnityEngine.Object.Instantiate(baked);
        GameObject go = new GameObject("Baked glove preview", typeof(MeshFilter), typeof(MeshRenderer));
        try
        {
            var vertices = mesh.vertices;
            for(int i=0;i<vertices.Length;i++) vertices[i]=wrist.InverseTransformPoint(skin.transform.TransformPoint(vertices[i]));
            var normals=mesh.normals;
            var normalMatrix=(wrist.worldToLocalMatrix*skin.transform.localToWorldMatrix).inverse.transpose;
            for(int i=0;i<normals.Length;i++) normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;
            mesh.vertices=vertices; mesh.normals=normals; mesh.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            go.GetComponent<MeshRenderer>().sharedMaterials=skin.sharedMaterials;
            preview.AddSingleGO(go);
            Vector3 index = wrist.InverseTransformPoint(bones.First(b=>b.xrHandJointID==XRHandJointID.IndexProximal).jointTransform.position);
            Vector3 little = wrist.InverseTransformPoint(bones.First(b=>b.xrHandJointID==XRHandJointID.LittleProximal).jointTransform.position);
            Vector3 up = ((index+little)*.5f).normalized;
            Vector3 normal=Vector3.Cross(index,little).normalized;
            if(name.StartsWith("Right")) normal=-normal;
            for(int side=0;side<2;side++)
            {
                var camera=preview.camera;
                Vector3 direction=(normal*(side==0?1:-1)+Vector3.Cross(up,normal)*.3f).normalized;
                camera.transform.position=mesh.bounds.center+direction*.4f;
                camera.transform.rotation=Quaternion.LookRotation(-direction,up);
                camera.orthographic=true; camera.orthographicSize=.13f; camera.nearClipPlane=.01f; camera.farClipPlane=2;
                camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.16f,.16f,.16f);
                preview.lights[0].intensity=1.2f; preview.lights[0].transform.rotation=camera.transform.rotation*Quaternion.Euler(25,25,0);
                preview.lights[1].intensity=.6f; preview.lights[1].transform.rotation=camera.transform.rotation*Quaternion.Euler(-25,-25,0);
                preview.ambientColor=new Color(.35f,.35f,.35f);
                preview.BeginPreview(new Rect(0,0,640,640),GUIStyle.none);
                preview.Render(true);
                var texture=preview.EndPreview();
                var old=RenderTexture.active;
                var rt=RenderTexture.GetTemporary(640,640,0,RenderTextureFormat.ARGB32);
                Graphics.Blit(texture,rt); RenderTexture.active=rt;
                var image=new Texture2D(640,640,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,640,640),0,0); image.Apply();
                File.WriteAllBytes("/private/tmp/glove-"+name+"-"+side+".png",image.EncodeToPNG());
                RenderTexture.active=old; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(image);
            }
        }
        finally { preview.Cleanup(); UnityEngine.Object.DestroyImmediate(mesh); }
    }
    static GlovePose Snapshot(JointToTransformReference[] refs,double time)
    {
        var p=new GlovePose(); p.Reset(true,time);
        foreach(var b in refs) if(b.xrHandJointID!=XRHandJointID.Palm) p.SetJoint(b.xrHandJointID.ToIndex(),new Pose(b.jointTransform.position,b.jointTransform.rotation));
        return p;
    }
    static void Check(bool condition,string message) { if(!condition) throw new Exception(message); }
}
#endif
