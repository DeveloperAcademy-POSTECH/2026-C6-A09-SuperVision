#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using SuperVision.CourseStart;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class ForestAppearanceChecks
{
    // Compare actual Terrain pixels, not just Transform matrices (Terrain ignores yaw).
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ForestEnvironmentScene.Path, OpenSceneMode.Single);
        var env = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ForestClimbEnvironment>(true)).Single();
        env.SetReveal(1);
        var terrain = env.GetComponentInChildren<Terrain>(true);
        var data = terrain.terrainData; var material = terrain.materialTemplate;
        var children = env.GetComponentsInChildren<Transform>(true);
        var positions = children.Select(t => t.localPosition).ToArray();
        var camera = new GameObject("Forest appearance check").AddComponent<Camera>(); camera.enabled = false;
        camera.gameObject.AddComponent<UniversalAdditionalCameraData>(); camera.cullingMask = 1 << 30;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
        camera.nearClipPlane = .01f; camera.fieldOfView = 75;
        int layer = terrain.gameObject.layer; terrain.gameObject.layer = 30;
        var anchor = new GameObject("Yawed climbing course").transform;
        var target = new RenderTexture(640, 480, 24); target.Create();
        try
        {
            env.PlaceAt(Vector3.zero);
            camera.transform.SetPositionAndRotation(new Vector3(0, 1.4f, -2), Quaternion.Euler(30, 0, 0));
            var before = Render(camera, target, Path.Combine(Path.GetTempPath(), "dyno-forest-original-ground.png"));
            int baselineGreen = before.Count(p => p.g > p.r * 1.1f && p.g > p.b * 1.1f);
            if (baselineGreen < 10000) throw new Exception("Authored green terrain not visible");
            foreach (float yaw in new[] { 25f, 67f, 180f })
            {
                anchor.SetPositionAndRotation(new Vector3(1, -.7f, -2), Quaternion.Euler(0, yaw, 0));
                env.FollowCourse(anchor); env.SendMessage("LateUpdate");
                if (env.transform.rotation != Quaternion.identity || terrain.transform.rotation != Quaternion.identity)
                    throw new Exception("Native Terrain and companion scenery must not inherit course yaw");
                for (int i = 1; i < children.Length; i++)
                    if (children[i].localPosition != positions[i]) throw new Exception("Authored scenery placement changed");
                camera.transform.SetPositionAndRotation(env.transform.TransformPoint(new Vector3(0, 1.4f, -2)), Quaternion.Euler(30, 0, 0));
                var after = Render(camera, target, Path.Combine(Path.GetTempPath(), "dyno-forest-placed-ground.png"));
                int changed = before.Where((p, i) => Mathf.Max(Mathf.Abs(p.r-after[i].r), Mathf.Abs(p.g-after[i].g), Mathf.Abs(p.b-after[i].b)) > 2).Count();
                if (changed > before.Length * .01f) throw new Exception("Placed terrain appearance drift: " + changed);
                if (terrain.terrainData != data || terrain.materialTemplate != material) throw new Exception("Designer terrain assets replaced");
                Debug.Log($"FOREST_APPEARANCE yaw={yaw} changedPixelsOver2={changed}/{before.Length} green={after.Count(p=>p.g>p.r*1.1f&&p.g>p.b*1.1f)}");
            }
            Debug.Log("FOREST_APPEARANCE_CHECKS_PASSED actual-terrain-pixels/authored-assets/translation/course-yaw-isolation");
        }
        finally
        {
            env.FollowCourse(null); terrain.gameObject.layer = layer; target.Release();
            UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(camera.gameObject); UnityEngine.Object.DestroyImmediate(anchor.gameObject);
        }
    }

    static Color32[] Render(Camera camera, RenderTexture target, string path)
    {
        var active = RenderTexture.active; var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG()); return texture.GetPixels32();
        }
        finally { RenderTexture.active = active; UnityEngine.Object.DestroyImmediate(texture); }
    }
}
#endif
