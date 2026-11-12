#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using SuperVision.CourseStart;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Isolated-project benchmark. Measures the grass callback's CPU submission cost,
// not GPU frame time or headset FPS. Both paths render identical instance sets.
public static class ForestSubmissionBenchmark
{
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ForestEnvironmentScene.Path, OpenSceneMode.Single);
        var env = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ForestClimbEnvironment>(true)).Single();
        env.SetReveal(1);
        var grass = env.GetComponentInChildren<DYNOCameraGrassInstances>(true);
        var draw = (Action<ScriptableRenderContext, Camera>)Delegate.CreateDelegate(typeof(Action<ScriptableRenderContext, Camera>), grass,
            typeof(DYNOCameraGrassInstances).GetMethod("Draw", BindingFlags.Instance | BindingFlags.NonPublic));
        var camera = new GameObject("Grass submission benchmark").AddComponent<Camera>();
        camera.enabled = false; camera.fieldOfView = 80; camera.nearClipPlane = .05f; camera.farClipPlane = 100;
        camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
        int oldLayer = grass.gameObject.layer; grass.gameObject.layer = 30; camera.cullingMask = 1 << 30;
        var target = new RenderTexture(640, 480, 24); target.Create();
        var watch = new Stopwatch();
        double elapsed = 0;
        long allocated = 0;
        Action<ScriptableRenderContext, Camera> timed = (context, rendered) => {
            if (rendered != camera) return;
            long before = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart(); draw(context, rendered); watch.Stop();
            elapsed = watch.Elapsed.TotalMilliseconds;
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        };
        RenderPipelineManager.beginCameraRendering -= draw;
        RenderPipelineManager.beginCameraRendering += timed;
        try
        {
            UnityEngine.Debug.Log($"FOREST_SUBMISSION_BENCH_DEVICE cpu={SystemInfo.processorType} gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceType} mono=640x480");
            foreach (bool moving in new[] { false, true })
            {
                var times = new[] { new List<double>(), new List<double>() };
                long[] bytes = new long[2];
                var stats = new DYNOCameraGrassInstances.RenderStats[2];
                // ABBA ordering limits order/cache bias; warm both paths before recording.
                for (int i = 0; i < 440; i++)
                {
                    int mode = (i % 4 == 0 || i % 4 == 3) ? 0 : 1;
                    grass.combineVisibleClusters = mode == 1;
                    env.PlaceAt(moving ? new Vector3(0, -i * .002f, 0) : Vector3.zero);
                    camera.transform.SetPositionAndRotation(env.transform.position + new Vector3(0, 1.6f, -2), Quaternion.Euler(20, 0, 0));
                    RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                    // Drain GPU work outside the measured callback so queue buildup
                    // from earlier samples does not bias the next CPU submission.
                    var readback = AsyncGPUReadback.Request(target); readback.WaitForCompletion();
                    if (readback.hasError) throw new Exception("Benchmark GPU readback failed");
                    stats[mode] = grass.LastGameStats;
                    if (i >= 40) { times[mode].Add(elapsed); bytes[mode] += allocated; }
                }
                if (stats[0].instances == 0 || stats[0].instances != stats[1].instances || stats[0].clusters != stats[1].clusters)
                    throw new Exception("Benchmark changed grass visibility");
                for (int mode = 0; mode < 2; mode++)
                {
                    times[mode].Sort(); var values = times[mode];
                    UnityEngine.Debug.Log($"FOREST_SUBMISSION_BENCH moving={moving} combined={mode==1} n={values.Count} medianMs={values[values.Count/2]:F4} p95Ms={values[(int)(values.Count*.95)-1]:F4} meanMs={values.Average():F4} allocBytesPerSample={bytes[mode]/values.Count} clusters={stats[mode].clusters} instances={stats[mode].instances} draws={stats[mode].draws} CPU-callback-only-not-FPS");
                }
            }
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering -= timed;
            RenderPipelineManager.beginCameraRendering += draw;
            grass.combineVisibleClusters = true; grass.gameObject.layer = oldLayer;
            target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }
}
#endif
