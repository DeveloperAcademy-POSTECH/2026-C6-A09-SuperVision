#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Observes the real island replay, including rope travel and checkpoint restoration.
public sealed class FloatingEnvironmentChecks
{
    readonly PlaceholderCourseView view;
    readonly int mode;
    readonly Transform[] children;
    readonly Vector3[] positions, scales;
    readonly Quaternion[] rotations;
    readonly Vector3 initialRoot;
    readonly Terrain terrain;
    readonly TerrainData data;
    readonly Material material;
    readonly DYNOCameraGrassInstances grass;
    readonly Matrix4x4[][] matrices;
    bool descended;
    int samples;
    readonly ForestClimbEnvironment environment;
    readonly MethodInfo updateEnvironment;
    readonly Material panorama;
    readonly GameObject dome, forest;
    bool firstRopeForest, lowerMapForest, secondRopeBlend, upperMapSky;
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;

    public FloatingEnvironmentChecks(PlaceholderCourseView view, int mode)
    {
        this.view = view; this.mode = mode;
        var visual = view.EnvironmentRoot.Find("Lv_Forest Environment");
        children = visual.GetComponentsInChildren<Transform>(true);
        positions = children.Select(t => t.localPosition).ToArray();
        scales = children.Select(t => t.localScale).ToArray();
        rotations = children.Select(t => t.localRotation).ToArray();
        initialRoot = view.EnvironmentRoot.position;
        terrain = visual.GetComponentInChildren<Terrain>(true);
        data = terrain.terrainData; material = terrain.materialTemplate;
        grass = visual.GetComponentInChildren<DYNOCameraGrassInstances>(true);
        matrices = grass.clusters.Select(c => c.matrices.ToArray()).ToArray();
        environment=UnityEngine.Object.FindFirstObjectByType<ForestClimbEnvironment>();
        updateEnvironment=typeof(ForestClimbEnvironment).GetMethod("LateUpdate",Private);
        object Read(string name)=>typeof(ForestClimbEnvironment).GetField(name,Private).GetValue(environment);
        panorama=(Material)Read("panoramaMaterial");
        dome=(GameObject)Read("panoramaDome");forest=(GameObject)Read("visualRoot");
        CaptureGround();
    }

    public void Verify()
    {
        Check(Quaternion.Angle(view.EnvironmentRoot.rotation, Quaternion.identity) < .001f &&
            Quaternion.Angle(terrain.transform.rotation, Quaternion.identity) < .001f, "Terrain inherited course/head yaw");
        Check(Vector3.Distance(view.EnvironmentRoot.position, view.Backdrop.transform.parent.position) < .015f,
            "Forest separated from island locomotion frame");
        Check(terrain.terrainData == data && terrain.materialTemplate == material, "Terrain assets changed");
        for (int i = 0; i < children.Length; i++)
            if (children[i].localPosition != positions[i] || children[i].localScale != scales[i] ||
                children[i].localRotation != rotations[i])
                throw new Exception("Authored scenery drift: " + children[i].name);
        descended |= view.EnvironmentRoot.position.y < initialRoot.y - .2f;
        VerifySkyTransition();
        samples++;
    }

    void VerifySkyTransition()
    {
        var first=view.ClimbRun.Rope;
        var second=first?.MainRun?.Rope;
        if(first!=null)Check(first.KnotCount==4&&Mathf.Abs(first.Length-.8f)<.0001f,"First rope must have four steps");
        if(second!=null)Check(second.KnotCount==6&&Mathf.Abs(second.Length-1.2f)<.0001f,"Second rope length changed");
        float expected=Mathf.Clamp01(((second?.Ascent ?? 0)+(second?.Phase==DemoRopeTraverse.Stage.Main || second?.Phase==DemoRopeTraverse.Stage.Finished ? second.MainRun.Motor.Height : 0))/1.2f);
        // Evaluate the real LateUpdate after the current simulated input, avoiding
        // depending on the Editor callback's ordering relative to player frames.
        updateEnvironment.Invoke(environment,null);
        Check(Mathf.Abs(panorama.GetFloat("_SkyAscent")-expected)<.0001f,"Sky did not follow second rope ascent");
        Check(dome.activeSelf==(expected>0)&&forest.activeSelf==(expected<.5f),"Cloud/forest visibility disagrees with second rope");
        if(first?.Phase==DemoRopeTraverse.Stage.Climb && first.Ascent>.2f) {
            Check(expected==0,"First rope changed the background");firstRopeForest=true;
        }
        if(first?.Phase==DemoRopeTraverse.Stage.Main && second==null) {
            Check(expected==0,"Lower map changed the background");lowerMapForest=true;
        }
        secondRopeBlend|=second?.Phase==DemoRopeTraverse.Stage.Climb && expected>.1f && expected<.9f;
        if(second?.Phase==DemoRopeTraverse.Stage.Main) {
            if(second.MainRun.Motor.Height>=second.Length-second.Ascent)Check(expected==1,"Sky did not finish during ordinary pulling");
            upperMapSky|=expected==1;
        }
    }

    public void Complete()
    {
        Verify();
        Check(descended, "Forest never followed ascent");
        Check(firstRopeForest&&lowerMapForest&&secondRopeBlend&&upperMapSky,"Sky transition replay missed a stage");
        Debug.Log("SECOND_ROPE_SKY_PASS firstRope=forest lowerMap=forest secondRope=blend upperMap=sky firstRope=0.8m secondRope=1.2m");
        for (int c = 0; c < matrices.Length; c++)
            Check(matrices[c].SequenceEqual(grass.clusters[c].matrices), "Authored grass matrices changed");
        Debug.Log($"FLOATING_ENVIRONMENT_CHECKS_PASSED mode={mode} samples={samples} terrain-yaw/assets/scenery/grass/ascent/rope/checkpoint");
    }

    void CaptureGround()
    {
        var camera = new GameObject("Island ground verification").AddComponent<Camera>();
        camera.enabled = false; camera.fieldOfView = 75; camera.nearClipPlane = .01f;
        camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
        int layer = terrain.gameObject.layer; terrain.gameObject.layer = 30; camera.cullingMask = 1 << 30;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
        var p = view.EnvironmentRoot.position + new Vector3(0, 0, -2);
        p.y = terrain.SampleHeight(p) + terrain.transform.position.y + 1.4f;
        camera.transform.SetPositionAndRotation(p, Quaternion.Euler(30, 0, 0));
        var target = new RenderTexture(640, 480, 24); target.Create();
        var texture = new Texture2D(640, 480, TextureFormat.RGB24, false);
        var active = RenderTexture.active;
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 640, 480), 0, 0); texture.Apply();
            int green = texture.GetPixels32().Count(pix => pix.g > pix.r * 1.1f && pix.g > pix.b * 1.1f);
            Check(green > 10000, "Island floor lost its authored green appearance");
            var path = Path.Combine(Path.GetTempPath(), $"dyno-island-{mode}-ground.png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Debug.Log($"FLOATING_GROUND_IMAGE mode={mode} greenPixels={green}/307200 path={path}");
        }
        finally
        {
            terrain.gameObject.layer = layer; RenderTexture.active = active;
            target.Release(); UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
#endif
