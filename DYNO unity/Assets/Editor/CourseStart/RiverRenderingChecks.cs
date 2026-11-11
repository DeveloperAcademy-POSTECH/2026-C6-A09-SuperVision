#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using SuperVision.CourseStart;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class RiverRenderingChecks
{
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ForestEnvironmentScene.Path, OpenSceneMode.Single);
        var environment = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ForestClimbEnvironment>(true)).Single();
        environment.SetReveal(1);
        var ripple = environment.GetComponentInChildren<RiverRipples>(true);
        var renderer = ripple.GetComponent<Renderer>(); ripple.enabled = false;
        var material = renderer.sharedMaterial;
        Check(material.shader.name == "Universal Render Pipeline/Lit", "Authored URP water shader preserved");
        var apply = (Action<double>)Delegate.CreateDelegate(typeof(Action<double>), ripple,
            typeof(RiverRipples).GetMethod("ApplyRipplesAt", BindingFlags.Instance | BindingFlags.NonPublic));
        var camera = new GameObject("Water comparison camera").AddComponent<Camera>(); camera.enabled = false;
        camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
        var target = new RenderTexture(640, 480, 24); target.Create();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.15f, .2f, .25f, 1);
        camera.cullingMask = 1 << 30; camera.nearClipPlane = .05f; camera.farClipPlane = 500;
        int layer = renderer.gameObject.layer; renderer.gameObject.layer = 30;
        var properties = new MaterialPropertyBlock();
        var original = new MaterialPropertyBlock(); renderer.GetPropertyBlock(original);
        try
        {
            var center = renderer.bounds.center;
            float radius = Mathf.Max(renderer.bounds.extents.x, renderer.bounds.extents.z);
            camera.transform.position = center + new Vector3(0, 1, -1).normalized * radius * 1.5f;
            camera.transform.LookAt(center); camera.fieldOfView = 65;
            foreach (double time in new[] { 0.0, 1.25, 11.0, 125.0, 36000.0 })
            {
                float phase = (float)(time * .804f);
                properties.Clear(); properties.SetFloat("_UnrelatedOwner", 42);
                // Exact previous CPU equations, including the currently unused detail values.
                properties.SetVector("_BaseMap_ST", new Vector4(4, 2, Mathf.Repeat(phase * .018f, 1), Mathf.Repeat(phase * .032f, 1)));
                properties.SetFloat("_BumpScale", 1 + .24f * Mathf.Sin(phase));
                properties.SetVector("_DetailAlbedoMap_ST", new Vector4(1.55f, -1.25f,
                    Mathf.Repeat(-phase * .012f + Mathf.Sin(phase * .72f) * .0281f * 1.35f, 1),
                    Mathf.Repeat(phase * .018f + Mathf.Cos(phase * .61f + .7f) * .0281f * 1.15f, 1)));
                properties.SetFloat("_DetailNormalMapScale", .55f * (1 + .45f * Mathf.Sin(phase * .76f + 1.1f)));
                renderer.SetPropertyBlock(properties); var before = Render(camera, target);
                properties.Clear(); properties.SetFloat("_UnrelatedOwner", 42); renderer.SetPropertyBlock(properties);
                apply(time); var after = Render(camera, target);
                renderer.GetPropertyBlock(properties);
                Check(properties.GetFloat("_UnrelatedOwner") == 42, "Other property-block owners preserved");
                Check(properties.GetFloat("_DetailNormalMapScale") == 0, "Unused detail updates omitted");
                Check(before.Distinct().Count() > 20, "Water is visible in the comparison");
                int changed = before.Where((pixel, i) => !pixel.Equals(after[i])).Count();
                Debug.Log($"RIVER_IMAGE_COMPARISON time={time} changedPixels={changed}/{before.Length}");
                Check(changed == 0, "Visible water must exactly match the preceding animation");
                if (time == 11) { Save(before, "dyno-river-before.png"); Save(after, "dyno-river-after.png"); }
            }
            var detail = new Material(material); detail.EnableKeyword("_DETAIL_MULX2"); renderer.sharedMaterial = detail;
            apply(11); renderer.GetPropertyBlock(properties);
            Check(properties.GetFloat("_DetailNormalMapScale") != 0, "Detail materials still receive animation");
            renderer.sharedMaterial = material; UnityEngine.Object.DestroyImmediate(detail);
            properties.Clear(); properties.SetFloat("_UnrelatedOwner", 17); renderer.SetPropertyBlock(properties);
            ripple.enabled = true;
            apply(-100); renderer.GetPropertyBlock(properties); var hiddenOffset = properties.GetVector("_BaseMap_ST");
            camera.cullingMask = 0; Render(camera, target); renderer.GetPropertyBlock(properties);
            Check(properties.GetVector("_BaseMap_ST") == hiddenOffset, "Hidden water does not update");
            camera.cullingMask = 1 << 30; Render(camera, target); renderer.GetPropertyBlock(properties);
            Check(properties.GetVector("_BaseMap_ST") != hiddenOffset, "Visible water resumes at current absolute time");
            ripple.enabled = false; renderer.GetPropertyBlock(properties);
            Check(properties.GetFloat("_UnrelatedOwner") == 17 && properties.GetVector("_BaseMap_ST") == Vector4.zero,
                "Disable restores the preceding property block");
            Check(renderer.sharedMaterial == material, "Shared material never replaced");
            Debug.Log("RIVER_RENDERING_CHECKS_PASSED exact-images/detail-keywords/visibility/absolute-phase/property-restore");
        }
        finally
        {
            ripple.enabled = false; renderer.sharedMaterial = material; renderer.gameObject.layer = layer;
            renderer.SetPropertyBlock(original.isEmpty ? null : original);
            target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }
    static Color32[] Render(Camera camera, RenderTexture target)
    {
        var previous = RenderTexture.active;
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
            return texture.GetPixels32();
        }
        finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(texture); }
    }
    static void Save(Color32[] pixels, string name)
    {
        var image = new Texture2D(640, 480, TextureFormat.RGB24, false); image.SetPixels32(pixels); image.Apply();
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), name), image.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(image);
    }
    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
}
#endif
