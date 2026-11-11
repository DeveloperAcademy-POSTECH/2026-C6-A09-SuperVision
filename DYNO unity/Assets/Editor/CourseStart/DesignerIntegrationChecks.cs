#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Hands;
using SuperVision.VirtualGloves;

public static class DesignerIntegrationChecks
{
    public static void Run()
    {
        var errors = new List<string>();
        Application.LogCallback capture = (message, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(message);
        };
        Application.logMessageReceived += capture;
        try
        {
            ValidateChildReferences();
            RunChecks();
            Check(errors.Count == 0, "Unity logged errors: " + string.Join("\n", errors));
            Debug.Log("DESIGNER_INTEGRATION_CHECKS_PASSED hierarchy/scene-load/assets/partial/loss/recovery/materials/source-isolation");
        }
        finally { Application.logMessageReceived -= capture; }
    }

    static void ValidateChildReferences()
    {
        var text = File.ReadAllText("Assets/Scenes/Lv_Forest_ClimbEnvironment.unity");
        var types = Regex.Matches(text, @"(?m)^--- !u!(\d+) &(-?\d+)")
            .Cast<Match>().ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);
        foreach (Match children in Regex.Matches(text, @"(?m)^  m_Children:\s*\n((?:  - \{fileID: -?\d+\}\n)+)"))
            foreach (Match child in Regex.Matches(children.Groups[1].Value, @"fileID: (-?\d+)"))
                Check(types.TryGetValue(child.Groups[1].Value, out var type) && (type == "4" || type == "224"),
                    "Transform child must reference a Transform, fileID " + child.Groups[1].Value);
    }

    static void RunChecks()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Lv_Forest_ClimbEnvironment.unity", OpenSceneMode.Single);
        var forest = scene.GetRootGameObjects().Single(x => x.name == "ClimbEnvironmentAnchor");
        var visuals = forest.transform.Find("Lv_Forest Environment");
        foreach (var tree in new[] {
            (name: "tree_01_fuller", position: new Vector3(-7.23f, .9570383f, -26.24f)),
            (name: "tree_02", position: new Vector3(-10.69f, 1.01f, -22.52f)) })
        {
            var instance = visuals.Find(tree.name);
            Check(instance != null, "Tree is a loaded environment child: " + tree.name);
            Check(Vector3.Distance(instance.localPosition, tree.position) < .00001f, "Authored tree placement: " + tree.name);
            Check(instance.GetComponentsInChildren<MeshRenderer>(true).Length > 0, "Tree renderer loaded: " + tree.name);
        }
        foreach (string name in new[] { "River", "DYNO_Grass_Instanced", "DYNO_WoodDeck_Center" })
            Check(visuals.Find(name) != null, "Authored environment child: " + name);
        var grass = visuals.GetComponentInChildren<DYNOCameraGrassInstances>(true);
        Check(grass.clusters.Length == 312 && grass.clusters.Sum(c => c.matrices.Length) == 5763, "Grass placement unchanged");
        Check(grass.clusters.All(c => c.mesh && c.lod1Mesh && c.matrices.Length <= 1023), "Valid instancing batches");
        Check(scene.GetRootGameObjects().Where(x => x.GetComponent<Camera>()).All(x => x.CompareTag("EditorOnly")), "Preview cameras editor-only");
        var environment = forest.GetComponent<SuperVision.CourseStart.ForestClimbEnvironment>();
        environment.SetReveal(0);
        Check(!grass.Visible && !visuals.gameObject.activeSelf, "Environment hidden before entry");
        environment.SetReveal(1);
        Check(grass.Visible && visuals.gameObject.activeSelf, "Environment revealed");
        var trees = new[] { visuals.Find("tree_01_fuller"), visuals.Find("tree_02") }
            .SelectMany(t => t.GetComponentsInChildren<Renderer>(true)).ToArray();
        Check(trees.Length > 0 && trees.All(r => r.enabled), "Authored trees initially visible");
        environment.SetDebugVegetation(true, false);
        Check(!grass.Visible && trees.All(r => r.enabled), "Grass can be hidden independently");
        environment.SetDebugVegetation(false, true);
        Check(grass.Visible && trees.All(r => !r.enabled), "Trees can be hidden independently");
        environment.SetDebugVegetation(true, true);
        Check(!grass.Visible && trees.All(r => !r.enabled), "Both vegetation groups can be hidden");
        environment.SetDebugVegetation(false, false);
        Check(grass.Visible && trees.All(r => r.enabled), "Vegetation can be restored");
        Check(visuals.GetComponentsInChildren<UnityEngine.Rendering.Volume>(true).All(v => v.enabled && v.sharedProfile != null), "Designer grade connected");
        environment.SetReveal(0);
        Check(!grass.Visible, "Instanced grass follows reverse exit");
        foreach (string side in new[] { "Left", "Right" }) VerifyGlove(side);
        VerifyPresentation();
    }
    static void VerifyPresentation()
    {
        var left = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO Left Glove Tracking.prefab");
        var right = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO Right Glove Tracking.prefab");
        var host = new GameObject("Presenter integration check");
        try
        {
            var presenter = host.AddComponent<VirtualGlovePresenter>();
            presenter.Initialize(left, right, left.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterial);
            var pose = new GlovePose(); pose.Reset(true, Time.realtimeSinceStartupAsDouble);
            pose.SetJoint(XRHandJointID.Wrist.ToIndex(), Pose.identity);
            pose.SetJoint(XRHandJointID.MiddleDistal.ToIndex(), new Pose(Vector3.forward*.1f,Quaternion.identity));
            presenter.SubmitSimulatedPose(0,pose); presenter.SubmitSimulatedPose(1,pose);
            Check(presenter.IsVisible(0) && presenter.IsVisible(1), "Both partial hands visible");
            presenter.SetPresentationEnabled(false);
            Check(!presenter.IsVisible(0) && !presenter.IsVisible(1), "Pause hides both hands");
            presenter.SetPresentationEnabled(true);
            Check(presenter.IsVisible(0) && presenter.IsVisible(1), "Resume restores both hands");
            pose.Reset(false,Time.realtimeSinceStartupAsDouble); presenter.SubmitSimulatedPose(0,pose);
            Check(!presenter.IsVisible(0) && presenter.IsVisible(1), "Tracking loss independent per hand");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }
    static void VerifyGlove(string side)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO " + side + " Glove Tracking.prefab");
        Check(prefab != null, "Glove prefab");
        var host = new GameObject("Glove integration check");
        host.SetActive(false);
        var reference = UnityEngine.Object.Instantiate(prefab, host.transform);
        var source = reference.GetComponentInChildren<XRHandSkeletonDriver>(true).jointTransformReferences.Where(x => x.jointTransform).ToArray();
        var template = reference.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterial;
        var display = new GameObject("Display"); display.transform.SetParent(host.transform);
        var rig = display.AddComponent<VirtualGloveRig>();
        try
        {
            rig.Initialize(prefab, template, Color.white);
            var dst = display.GetComponentInChildren<XRHandSkeletonDriver>(true).jointTransformReferences.Where(x => x.jointTransform).ToArray();
            var wrist = dst.Single(x => x.xrHandJointID == XRHandJointID.Wrist).jointTransform;
            var pose = new GlovePose(); pose.Reset(true, 1);
            foreach (var b in source) if (b.xrHandJointID != XRHandJointID.Palm)
                pose.SetJoint(b.xrHandJointID.ToIndex(), new Pose(b.jointTransform.position, b.jointTransform.rotation));
            rig.Apply(pose, 1); Check(rig.Visible, "Full pose visible");
            var positions = dst.Select(b => b.jointTransform.localPosition).ToArray();
            for (int k = 0; k < 30; k++) rig.Apply(pose, 1);
            for (int i = 0; i < dst.Length; i++) Check(Vector3.Distance(dst[i].jointTransform.localPosition, positions[i]) < .00001f, "Repeated samples cannot drift");
            foreach (float size in new[] { .8f, 1f, 1.2f })
            {
                var root = source.Single(x => x.xrHandJointID == XRHandJointID.Wrist).jointTransform;
                for (int frame = 0; frame < 60; frame++)
                {
                    double now = 2 + frame / 60.0;
                    pose.Reset(true, now);
                    foreach (var b in source) if (b.xrHandJointID != XRHandJointID.Palm)
                        pose.SetJoint(b.xrHandJointID.ToIndex(), new Pose(root.position + (b.jointTransform.position-root.position)*size, b.jointTransform.rotation));
                    rig.Apply(pose, now); Check(rig.Visible, "Size pose visible");
                    Check(Vector3.Distance(wrist.position, root.position) < .00001f, "Wrist follows tracking");
                }
            }
            foreach (var skin in display.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Check(skin.sharedMaterials.Length == 4, "Authored materials preserved");
                var mesh = new Mesh(); skin.BakeMesh(mesh);
                Check(mesh.vertices.All(v => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z)), "Finite skinning");
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            pose.Reset(true, 10);
            pose.SetJoint(XRHandJointID.Wrist.ToIndex(), Pose.identity);
            pose.SetJoint(XRHandJointID.MiddleDistal.ToIndex(), new Pose(Vector3.forward*.1f, Quaternion.identity));
            rig.Apply(pose, 10); Check(rig.Visible, "Partial touch anchors remain visible");
            rig.Apply(pose, 10.2); Check(!rig.Visible, "Stale hidden");
            rig.Apply(pose, 10); Check(rig.Visible, "Recovery visible");
            pose.TryGetJoint(XRHandJointID.MiddleDistal.ToIndex(), out var unchanged);
            Check(unchanged.position == Vector3.forward*.1f, "Raw contact unchanged");
            pose.Reset(false, 11); rig.Apply(pose, 11); Check(!rig.Visible, "Loss hidden");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }
    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
}
#endif
