#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using SuperVision.ExperimentalClimb;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class ChalkGrabRenderingChecks
{
    // Observe an actual XR-acquired hold. Never force a Holding state to make this pass.
    public static void Verify(ExperimentalClimbRun run, int id, bool compareImage)
    {
        if (run.Motor.Grips.Held(0) != id && run.Motor.Grips.Held(1) != id)
            throw new Exception("Chalk check requires a real held contact");
        var surfaces = run.Holds[id].GetComponentsInChildren<Renderer>()
            .Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
        var block = new MaterialPropertyBlock();
        foreach (var surface in surfaces)
        {
            surface.GetPropertyBlock(block);
            if (surface.sharedMaterial.shader.name != "SuperVision/Climbing/Hold Chalk Surface" ||
                block.GetFloat("_ChalkStrength") <= 0 || block.GetTexture("_ChalkMask") == null)
                throw new Exception("Actual grab did not paint chalk on hold " + id);
        }
        if (surfaces.Length == 0) throw new Exception("No visible hold surface for chalk check");
        if (compareImage) CompareImage(surfaces);
    }

    static void CompareImage(Renderer[] surfaces)
    {
        var eye = Camera.main.transform.position;
        var bounds = surfaces[0].bounds;
        foreach (var surface in surfaces.Skip(1)) bounds.Encapsulate(surface.bounds);
        var camera = new GameObject("Actual grab chalk comparison").AddComponent<Camera>(); camera.enabled = false;
        camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
        camera.cullingMask = 1 << 30; camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black; camera.nearClipPlane = .001f; camera.fieldOfView = 45;
        camera.transform.position = bounds.center + (eye - bounds.center).normalized * bounds.extents.magnitude * 3.2f;
        camera.transform.LookAt(bounds.center);
        var target = new RenderTexture(512, 512, 24); target.Create();
        var blocks = surfaces.Select(r => { var b = new MaterialPropertyBlock(); r.GetPropertyBlock(b); return b; }).ToArray();
        var layers = surfaces.Select(r => r.gameObject.layer).ToArray();
        try
        {
            for (int i = 0; i < surfaces.Length; i++) surfaces[i].gameObject.layer = 30;
            var painted = Render(camera, target, "dyno-chalk-grab-after.png");
            for (int i = 0; i < surfaces.Length; i++)
            {
                var clean = new MaterialPropertyBlock(); surfaces[i].GetPropertyBlock(clean);
                clean.SetFloat("_ChalkStrength", 0); surfaces[i].SetPropertyBlock(clean);
            }
            var cleanPixels = Render(camera, target, "dyno-chalk-grab-before.png");
            int changed = painted.Where((p, i) => !p.Equals(cleanPixels[i])).Count();
            if (changed < 10) throw new Exception("Chalk data exists but no visible chalk pixels after actual grab");
            Debug.Log($"ACTUAL_GRAB_CHALK_IMAGE_PASSED changedPixels={changed}/{painted.Length}");
        }
        finally
        {
            for (int i = 0; i < surfaces.Length; i++) { surfaces[i].SetPropertyBlock(blocks[i]); surfaces[i].gameObject.layer = layers[i]; }
            target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }

    static Color32[] Render(Camera camera, RenderTexture target, string name)
    {
        var previous = RenderTexture.active; var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply();
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), name), image.EncodeToPNG());
            return image.GetPixels32();
        }
        finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(image); }
    }
}
#endif
