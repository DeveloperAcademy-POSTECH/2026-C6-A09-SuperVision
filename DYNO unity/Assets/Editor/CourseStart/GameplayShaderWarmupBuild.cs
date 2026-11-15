#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Builds the compact, scene-scoped variant collection used before a climb starts.</summary>
public sealed class GameplayShaderWarmupBuild : IPreprocessBuildWithReport
{
    const string AssetPath = "Assets/Resources/GameplayShaderWarmup.shadervariants";
    static readonly string[] EntryRoots = {
        ReachMeasurementSetup.ScenePath,
        ForestEnvironmentScene.Path,
        "Assets/Prefabs/Hold_Base.prefab",
        "Assets/Resources/DioramaMinimap.prefab"
    };
    // These shaders are created from Resources at runtime, so scene dependency
    // collection alone cannot see them.
    static readonly string[] RuntimeShaders = {
        "GameplayTransitionVeil", "GameplayDim", "ForestPanoramaFade", "ForestGroundFade",
        "CliffSurface", "DemoRopeFade", "JumpCharge", "SummitChalk", "HoldChalkSurface",
        "MountainMinimapSurface", "MinimapCallout", "DioramaEntryOutline"
    };
    // The forest terrain material is instantiated by the environment setup, so it
    // is not reliably reached through the initial scene dependency traversal.
    static readonly string[] RuntimeShaderAssets = {
        "Assets/Environment/DYNOTerrain/DYNOTerrainRockGrey.shader"
    };
    static readonly PassType[] EntryPasses = {
        PassType.Normal,
        PassType.ScriptableRenderPipeline
    };

    public int callbackOrder => -1000;

    [MenuItem("Tools/SuperVision/Rendering/Rebuild gameplay shader warmup")]
    public static void RebuildMenu() => Rebuild(log: true);

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform == BuildTarget.VisionOS)
            Rebuild(log: true);
    }

    // Kept public for batch verification without opening the Unity UI.
    public static void RebuildForVerification() => Rebuild(log: true);

    static void Rebuild(bool log)
    {
        string directory = Path.GetDirectoryName(AssetPath);
        if (!AssetDatabase.IsValidFolder(directory))
            Directory.CreateDirectory(directory);

        var collection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(AssetPath);
        if (collection == null)
        {
            collection = new ShaderVariantCollection { name = "GameplayShaderWarmup" };
            AssetDatabase.CreateAsset(collection, AssetPath);
        }

        collection.Clear();
        var seen = new HashSet<Shader>();
        foreach (string root in EntryRoots.Where(File.Exists))
        foreach (string dependency in AssetDatabase.GetDependencies(root, true))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(dependency);
            if (material != null) AddMaterial(collection, material, seen);
        }

        foreach (string resourceName in RuntimeShaders)
        {
            var shader = Resources.Load<Shader>(resourceName);
            if (shader != null) AddVariants(collection, shader, Array.Empty<string>(), seen);
        }
        foreach (string assetPath in RuntimeShaderAssets)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(assetPath);
            if (shader != null) AddVariants(collection, shader, Array.Empty<string>(), seen);
        }

        EditorUtility.SetDirty(collection);
        AssetDatabase.SaveAssets();
        if (log)
            Debug.Log($"[GameplayShaderWarmup] Built {collection.variantCount} variants across {collection.shaderCount} shaders.");
    }

    static void AddMaterial(ShaderVariantCollection collection, Material material, HashSet<Shader> seen)
    {
        if (material == null || material.shader == null) return;
        AddVariants(collection, material.shader, material.shaderKeywords, seen);
    }

    static void AddVariants(ShaderVariantCollection collection, Shader shader, string[] keywords, HashSet<Shader> seen)
    {
        // Include the exact material state plus the XR instanced state. The latter
        // is the variant proven in the device crash path, not an editor-only guess.
        var sets = new[] {
            keywords,
            keywords.Concat(new[] { "INSTANCING_ON" }).ToArray(),
            keywords.Concat(new[] { "STEREO_INSTANCING_ON" }).ToArray(),
            keywords.Concat(new[] { "INSTANCING_ON", "STEREO_INSTANCING_ON" }).ToArray()
        };
        foreach (var pass in EntryPasses)
        foreach (var set in sets)
        {
            try { collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, set)); }
            catch (ArgumentException) { /* A shader may not expose this keyword combination. */ }
        }
        seen.Add(shader);
    }
}
#endif
