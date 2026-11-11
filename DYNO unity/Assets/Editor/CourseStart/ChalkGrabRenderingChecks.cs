#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using SuperVision.Climbing;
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
        if (compareImage)
        {
            VerifyCachedFrames(run.Holds[id].GetComponent<HoldFeedbackController>());
            CompareImage(surfaces);
        }
    }

    static void VerifyCachedFrames(HoldFeedbackController feedback)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var anchors = (IList)typeof(HoldFeedbackController).GetField("chalkAnchors", flags).GetValue(feedback);
        var update = (Action)Delegate.CreateDelegate(typeof(Action), feedback,
            typeof(HoldFeedbackController).GetMethod("UpdateChalkResidue", flags));
        var child = feedback.transform; var parent = child.parent;
        var position = child.localPosition; var rotation = child.localRotation; var scale = child.localScale;
        var parentPosition = parent.localPosition; var parentRotation = parent.localRotation; var parentScale = parent.localScale;
        var savedBlocks = new System.Collections.Generic.List<(Renderer renderer, MaterialPropertyBlock block)>();
        foreach (var anchor in anchors)
        {
            var renderer = (Renderer)anchor.GetType().GetField("renderer").GetValue(anchor);
            var saved = new MaterialPropertyBlock(); renderer.GetPropertyBlock(saved); savedBlocks.Add((renderer, saved));
        }
        var block = new MaterialPropertyBlock(); float maxDelta = 0;
        try
        {
            for (int step = 0; step < 12; step++)
            {
                parent.localPosition = parentPosition + new Vector3(.1f * step, -.7f * step, .03f * step);
                parent.localRotation = parentRotation * (step % 3 == 0 ? Quaternion.Euler(8, 37, -5) : Quaternion.identity);
                parent.localScale = Vector3.Scale(parentScale, step % 3 == 0 ? new Vector3(.8f, 1.2f, .9f) : Vector3.one);
                child.localPosition = position + Vector3.up * (step % 2 == 0 ? .000001f : .1f);
                child.localRotation = rotation * (step % 2 == 0 ? Quaternion.Euler(12, 24, 7) : Quaternion.identity);
                child.localScale = scale * (step % 2 == 0 ? .92f : 1f);
                foreach (var anchor in anchors)
                {
                    var type = anchor.GetType();
                    var renderer = (Renderer)type.GetField("renderer").GetValue(anchor);
                    renderer.GetPropertyBlock(block);
                    if (step == 11) block.Clear();
                    block.SetVector("_ChalkCenterWS", Vector4.one * 999); // Another writer must not leave a stale center.
                    block.SetFloat("_CacheCheckOtherOwner", 77); renderer.SetPropertyBlock(block);
                }
                // Repeat unchanged transforms as well as movement: both paths must preserve the old equations.
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    if (step == 11 && repeat == 1)
                    {
                        // Clearing a block without moving must restore the cached basis too.
                        foreach (var saved in savedBlocks)
                        {
                            block.Clear(); block.SetFloat("_CacheCheckOtherOwner", 77);
                            saved.renderer.SetPropertyBlock(block);
                        }
                    }
                    update();
                    foreach (var anchor in anchors)
                    {
                        var type = anchor.GetType();
                        var renderer = (Renderer)type.GetField("renderer").GetValue(anchor); var frame = renderer.transform;
                        var center = (Vector3)type.GetField("center").GetValue(anchor);
                        var width = frame.TransformVector((Vector3)type.GetField("width").GetValue(anchor));
                        var height = frame.TransformVector((Vector3)type.GetField("height").GetValue(anchor));
                        renderer.GetPropertyBlock(block);
                        var expected = new[] { (Vector4)frame.TransformPoint(center), (Vector4)width.normalized,
                            (Vector4)height.normalized, (Vector4)Vector3.Cross(width, height).normalized,
                            new Vector4(width.magnitude, height.magnitude, 0, 0) };
                        var names = new[] { "_ChalkCenterWS", "_ChalkTangentWS", "_ChalkBitangentWS", "_ChalkNormalWS", "_ChalkSize" };
                        for (int i = 0; i < names.Length; i++) maxDelta = Mathf.Max(maxDelta, (block.GetVector(names[i]) - expected[i]).magnitude);
                        if (maxDelta > .00001f || block.GetFloat("_CacheCheckOtherOwner") != 77)
                            throw new Exception("Cached chalk frame differs from original transform equations");
                    }
                }
            }
            Debug.Log($"CHALK_FRAME_CACHE_CHECKS_PASSED cases=24 maxVectorDelta={maxDelta} translation/rotation/scale/compression/property-ownership");
        }
        finally
        {
            parent.SetLocalPositionAndRotation(parentPosition, parentRotation); parent.localScale = parentScale;
            child.SetLocalPositionAndRotation(position, rotation); child.localScale = scale;
            foreach (var saved in savedBlocks) saved.renderer.SetPropertyBlock(saved.block);
            update(); Physics.SyncTransforms();
        }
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
