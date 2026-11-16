#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SuperVision.CourseStart;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class GrassBatchingChecks
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ForestEnvironmentScene.Path, OpenSceneMode.Single);
        var environment = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ForestClimbEnvironment>(true)).Single();
        environment.SetReveal(1);
        var grass = environment.GetComponentInChildren<DYNOCameraGrassInstances>(true);
        var draw = (Action<ScriptableRenderContext, Camera>)Delegate.CreateDelegate(typeof(Action<ScriptableRenderContext, Camera>),
            grass, typeof(DYNOCameraGrassInstances).GetMethod("Draw", Private));
        var camera = new GameObject("Grass batching checks").AddComponent<Camera>();
        camera.enabled = false; camera.aspect = 1.5f; camera.fieldOfView = 90;
        camera.nearClipPlane = .05f; camera.farClipPlane = 200;
        int cases = 0;
        try
        {
            foreach (float yaw in new[] { 0f, 67f, 180f })
            foreach (float distance in new[] { 0f, 5f, 10000f })
            {
                environment.PlaceAt(new Vector3(2, -.8f, -3));
                grass.lod1Distance = distance;
                camera.transform.SetPositionAndRotation(environment.transform.TransformPoint(new Vector3(0, 1.6f, -2)),
                    Quaternion.Euler(15, yaw, 0));
                Compare(grass, draw, camera); cases++;
            }
            // Cover every authored cluster, including >1023 instances per shared mesh.
            environment.PlaceAt(Vector3.zero);
            grass.lod1Distance = 5;
            camera.orthographic = true; camera.orthographicSize = 100;
            camera.transform.SetPositionAndRotation(new Vector3(0, 80, 0), Quaternion.Euler(90, 0, 0));
            Compare(grass, draw, camera);
            Check(grass.LastGameStats.instances == 5763, "All authored grass survives batching");
            Check(grass.LastGameStats.draws < 12, "Full-scene grouping reduces the 312 submissions");
            Debug.Log($"GRASS_BATCH_FULL_SCENE clusters=312 instances=5763 draws={grass.LastGameStats.draws}");
            var hidden = grass.Visible; grass.Visible = false; draw(default, camera);
            Check(grass.LastGameStats.instances == 0, "Hidden grass submits nothing"); grass.Visible = hidden;
            camera.cullingMask = 0; draw(default, camera);
            Check(grass.LastGameStats.draws == 0, "Camera layer mask excludes grass"); camera.cullingMask = -1;
            camera.transform.position = Vector3.one * 10000; Compare(grass, draw, camera);
            Check(grass.LastGameStats.draws == 0, "Fully culled grass submits nothing");
            CompareMotion(environment, grass, draw, camera);
            CompareImages(grass);
            Debug.Log($"GRASS_BATCHING_CHECKS_PASSED views={cases} visibility/lod/matrices/limits/hidden/layers/images");
        }
        finally { UnityEngine.Object.DestroyImmediate(camera.gameObject); }
    }

    static void CompareMotion(ForestClimbEnvironment environment, DYNOCameraGrassInstances grass,
        Action<ScriptableRenderContext, Camera> draw, Camera camera)
    {
        camera.orthographic = false;
        var root = environment.transform;
        try
        {
            // Includes a sub-millimetre move, large ascent, a rotated/scaled fallback,
            // and restoration. Compare verifies every submitted matrix against full multiplication.
            for (int step = 0; step < 8; step++)
            {
                root.SetPositionAndRotation(new Vector3(step * .1f, step == 1 ? -.000001f : -step * 3f, -.2f * step),
                    step == 4 ? Quaternion.Euler(8, 37, 0) : Quaternion.identity);
                root.localScale = step == 4 ? new Vector3(.8f, 1.2f, .9f) : Vector3.one;
                camera.transform.SetPositionAndRotation(root.TransformPoint(new Vector3(0, 1.6f, -2)),
                    root.rotation * Quaternion.Euler(15, step % 2 == 0 ? 0 : 180, 0));
                Compare(grass, draw, camera);
            }
            root.localScale = Vector3.one; environment.PlaceAt(Vector3.zero);
            camera.orthographic = true; camera.orthographicSize = 100;
            camera.transform.SetPositionAndRotation(new Vector3(0, 80, 0), Quaternion.Euler(90, 0, 0));
            Compare(grass, draw, camera);
            Check(grass.LastGameStats.instances == 5763, "Re-entered clusters restore all original instances");
            Debug.Log("GRASS_MOTION_CACHE_CHECKS_PASSED translation/rotation/scale/camera-turns/checkpoint/all-matrices");
        }
        finally { root.localScale = Vector3.one; environment.PlaceAt(Vector3.zero); }
    }

    static void Compare(DYNOCameraGrassInstances grass, Action<ScriptableRenderContext, Camera> draw, Camera camera)
    {
        grass.combineVisibleClusters = false; draw(default, camera);
        var before = grass.LastGameStats;
        grass.combineVisibleClusters = true; draw(default, camera);
        var after = grass.LastGameStats;
        Check(before.clusters == after.clusters && before.instances == after.instances, "Visibility unchanged");
        Check(after.draws <= before.draws, "Combined submissions cannot exceed original cluster submissions");
        var world = grass.transform.parent.localToWorldMatrix;
        var planes = GeometryUtility.CalculateFrustumPlanes(camera);
        var expected = new Dictionary<Mesh, List<Matrix4x4>>();
        foreach (var c in grass.clusters)
        {
            var e = c.bounds.extents;
            var x = world.MultiplyVector(new Vector3(e.x, 0, 0));
            var y = world.MultiplyVector(new Vector3(0, e.y, 0));
            var z = world.MultiplyVector(new Vector3(0, 0, e.z));
            var bounds = new Bounds(world.MultiplyPoint3x4(c.bounds.center), 2 * new Vector3(
                Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)));
            if (!GeometryUtility.TestPlanesAABB(planes, bounds)) continue;
            var mesh = c.lod1Mesh != null && (camera.transform.position - bounds.center).sqrMagnitude > grass.lod1Distance * grass.lod1Distance ? c.lod1Mesh : c.mesh;
            if (!expected.TryGetValue(mesh, out var matrices)) expected.Add(mesh, matrices = new List<Matrix4x4>());
            foreach (var matrix in c.matrices) matrices.Add(world * matrix * Matrix4x4.Scale(Vector3.one * grass.grassScale));
        }
        int actualTotal = 0;
        var batches = (IDictionary)typeof(DYNOCameraGrassInstances).GetField("batches", Private).GetValue(grass);
        foreach (DictionaryEntry item in batches)
        {
            var type = item.Value.GetType();
            int count = (int)type.GetField("count").GetValue(item.Value);
            actualTotal += count;
            var pages = (Matrix4x4[][])type.GetField("pages").GetValue(item.Value);
            Check(pages.All(p => p.Length <= 1023), "Instancing API batch limit");
            if (!expected.TryGetValue((Mesh)item.Key, out var matrices)) { Check(count == 0, "No invisible mesh group"); continue; }
            Check(count == matrices.Count, "Per-mesh instance count and LOD preserved");
            for (int i = 0; i < count; i++)
            for (int j = 0; j < 16; j++)
                Check(Mathf.Abs(pages[i / 1023][i % 1023][j] - matrices[i][j]) < .00001f, "Grass position and scale preserved");
        }
        Check(actualTotal == expected.Values.Sum(m => m.Count), "No lost/duplicated instances");
        Debug.Log($"GRASS_BATCH_VIEW clusters={before.clusters} instances={before.instances} draws={before.draws}->{after.draws}");
    }

    static void CompareImages(DYNOCameraGrassInstances grass)
    {
        var cameras = new List<Camera>();
        var oldLayer = grass.gameObject.layer;
        grass.gameObject.layer = 30;
        try
        {
            Color32[][] images = new Color32[2][];
            for (int mode = 0; mode < 2; mode++)
            {
                grass.combineVisibleClusters = mode == 1;
                var camera = new GameObject("Grass visual comparison " + mode).AddComponent<Camera>(); cameras.Add(camera);
                camera.enabled = false; camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
                camera.fieldOfView = 80; camera.nearClipPlane = .05f; camera.farClipPlane = 100;
                camera.transform.position = new Vector3(0, 1.6f, -2);
                camera.transform.rotation = Quaternion.Euler(20, 0, 0);
                camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
                var target = new RenderTexture(640, 480, 24); target.Create();
                var texture = new Texture2D(640, 480, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                    Check(grass.LastGameStats.instances > 0, "Render callback submitted grass");
                    RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 640, 480), 0, 0); texture.Apply();
                    images[mode] = texture.GetPixels32();
                    File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "dyno-grass-" + (mode == 0 ? "before" : "after") + ".png"), texture.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = previous;
                    target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(texture);
                }
            }
            Check(images[0].Distinct().Count() > 20, "Image must contain shaded grass, not only a background");
            int changed = 0, maxDelta = 0;
            for (int i = 0; i < images[0].Length; i++)
            {
                var a = images[0][i]; var b = images[1][i];
                int delta = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b));
                maxDelta = Mathf.Max(maxDelta, delta); if (delta > 2) changed++;
            }
            Debug.Log($"GRASS_IMAGE_COMPARISON changedPixelsOver2={changed}/{images[0].Length} maxChannelDelta={maxDelta}");
            Check(changed < images[0].Length * .005f, "Batching must preserve the rendered grass image");
        }
        finally
        {
            grass.gameObject.layer = oldLayer; grass.combineVisibleClusters = true;
            foreach (var camera in cameras) UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }
    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
}
#endif
