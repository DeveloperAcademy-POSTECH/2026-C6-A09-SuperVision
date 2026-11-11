#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using SuperVision.CourseStart;
public static class GloveEditorAssets
{
    public const string Folder = "Assets/Samples/XR Hands/1.7.3/HandVisualizer/Prefabs/";
    public static void Configure(PlaceholderCourseView view)
    {
        view.gloveMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/VirtualGlove.mat");
        if (view.gloveMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader missing");
            view.gloveMaterial = new Material(shader);
            view.gloveMaterial.SetFloat("_Smoothness", .25f);
            AssetDatabase.CreateAsset(view.gloveMaterial, "Assets/Materials/VirtualGlove.mat");
        }
        view.leftGlovePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO Left Glove Tracking.prefab");
        view.rightGlovePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO Right Glove Tracking.prefab");
        if (view.leftGlovePrefab == null || view.rightGlovePrefab == null) throw new InvalidOperationException("XR Hands sample rigs missing");
    }
}
#endif
