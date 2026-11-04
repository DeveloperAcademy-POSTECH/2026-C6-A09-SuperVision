#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class MinimapArrowSetup
{
    public static void Run()
    {
        try
        {
            const string asset = "Assets/Art/Minimap/Arrow.fbx";
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
            var root = new GameObject("Minimap position arrow");
            var model = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(asset), root.transform);
            var renderers = model.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length != 1) throw new Exception("Expected one arrow mesh");
            var bounds = renderers[0].bounds;
            Debug.Log("ARROW_IMPORTED_BOUNDS " + bounds.ToString("F5"));
            // FBX imports with the tip along Unity +Y. Keep the root neutral for path rotation.
            if (bounds.size.y < bounds.size.x || bounds.size.y < bounds.size.z) throw new Exception("Check arrow tip axis");
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.color = renderers[0].sharedMaterial.color;
            material.SetFloat("_Smoothness", .2f);
            const string materialPath = "Assets/Art/Minimap/Arrow_Warm_Orange.mat";
            var saved = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (saved == null) AssetDatabase.CreateAsset(material, materialPath);
            else { EditorUtility.CopySerialized(material, saved); UnityEngine.Object.DestroyImmediate(material); material = saved; }
            renderers[0].sharedMaterial = material;
            float scale = .16f / bounds.size.y;
            model.transform.localScale *= scale;
            model.transform.localPosition = -bounds.center * scale;
            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/MinimapPositionMarker.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            DioramaMinimapChecks.Verify();
            Debug.Log("MINIMAP_ARROW_SETUP_PASSED");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
#endif
