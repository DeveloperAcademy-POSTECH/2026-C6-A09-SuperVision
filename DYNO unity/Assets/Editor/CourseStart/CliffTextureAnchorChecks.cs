#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Render the production shader, then move the rock and camera together. A mark
// painted on the rock must stay on the same pixels, including normal-map detail.
public static class CliffTextureAnchorChecks
{
    public static void Run()
    {
        int exit = 1;
        GameObject cameraObject = null, cube = null;
        Material material = null;
        Texture2D pattern = null, readback = null;
        RenderTexture target = null;
        try
        {
            var shader = Resources.Load<Shader>("CliffSurface");
            if (shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new Exception("Cliff shader missing, unsupported or failed to compile");
            material = new Material(shader);
            material.SetFloat("_Cull", 0);
            material.SetFloat("_TextureTiling", .75f);
            pattern = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
            pattern.wrapMode = TextureWrapMode.Repeat;
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                pattern.SetPixel(x, y, new Color(.5f + .35f * Mathf.Sin(x * .37f), .5f + .35f * Mathf.Cos(y * .29f), .8f, 1));
            pattern.Apply();
            cameraObject = new GameObject("Texture anchor check camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false; camera.orthographic = true; camera.orthographicSize = 1;
            camera.nearClipPlane = .1f; camera.farClipPlane = 20; camera.aspect = 1;
            cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.GetComponent<Renderer>().enabled = false;
            var mesh = cube.GetComponent<MeshFilter>().sharedMesh;
            target = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            target.Create();
            readback = new Texture2D(256, 256, TextureFormat.RGBA32, false, true);
            foreach (bool normals in new[] { false, true })
            {
                material.SetTexture("_BaseMap", normals ? Texture2D.whiteTexture : pattern);
                material.SetTexture("_NormalMap", pattern);
                material.SetFloat("_NormalStrength", normals ? 1 : 0);
                material.SetFloat("_Unlit", normals ? 0 : 1);
                foreach (var rotation in new[] { Quaternion.identity, Quaternion.Euler(23, 37, 11) })
                {
                    Color32[] Render(Vector3 offset)
                    {
                        camera.transform.SetPositionAndRotation(offset + new Vector3(0, 0, -3), Quaternion.identity);
                        using (var command = new CommandBuffer())
                        {
                            command.SetRenderTarget(target);
                            command.ClearRenderTarget(true, true, Color.black);
                            command.SetViewProjectionMatrices(camera.worldToCameraMatrix, GL.GetGPUProjectionMatrix(camera.projectionMatrix, true));
                            command.DrawMesh(mesh, Matrix4x4.TRS(offset, rotation, Vector3.one), material, 0, 0);
                            Graphics.ExecuteCommandBuffer(command);
                        }
                        var previous = RenderTexture.active; RenderTexture.active = target;
                        readback.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); readback.Apply();
                        RenderTexture.active = previous;
                        return readback.GetPixels32();
                    }
                    var initial = Render(Vector3.zero);
                    double energy = 0; foreach (var pixel in initial) energy += pixel.r + pixel.g + pixel.b;
                    if (energy < 100000) throw new Exception("Render is empty; cannot validate texture anchoring");
                    foreach (var offset in new[] { new Vector3(0, -.27f, 0), new Vector3(.23f, -1.13f, .41f) })
                    {
                        var moved = Render(offset); double error = 0;
                        for (int i = 0; i < moved.Length; i++) error += Math.Abs(moved[i].r - initial[i].r) + Math.Abs(moved[i].g - initial[i].g) + Math.Abs(moved[i].b - initial[i].b);
                        error /= moved.Length * 3.0;
                        Debug.Log($"CLIFF_TEXTURE_ANCHOR normals={normals} rotation={rotation.eulerAngles} offset={offset} meanPixelError={error:F5}");
                        if (error > .1) throw new Exception("Texture slides over the moving rock: " + error);
                    }
                }
            }
            Debug.Log("CLIFF_TEXTURE_ANCHOR_PASSED: 8 rendered translation comparisons for albedo and normal detail");
            exit = 0;
        }
        catch (Exception error) { Debug.LogException(error); }
        finally
        {
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            foreach (var item in new UnityEngine.Object[] { cameraObject, cube, material, pattern, readback })
                if (item != null) UnityEngine.Object.DestroyImmediate(item);
        }
        EditorApplication.Exit(exit);
    }
}
#endif
