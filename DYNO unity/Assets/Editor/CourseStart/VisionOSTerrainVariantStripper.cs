#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

// The current project has no terrain holes. Match URP's own Terrain Holes
// stripping rule, but only for visionOS so other platforms keep their settings.
public sealed class VisionOSTerrainVariantStripper : IPreprocessBuildWithReport, IPreprocessShaders
{
    static bool stripForBuild;
    public int callbackOrder => 1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        stripForBuild = report.summary.platform == BuildTarget.VisionOS;
        if (!stripForBuild) return;
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainData"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var terrain = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (terrain == null) continue;
            var holes = terrain.GetHoles(0, 0, terrain.holesResolution, terrain.holesResolution);
            foreach (bool filled in holes)
                if (!filled) {
                    stripForBuild = false;
                    Debug.LogWarning("[VisionOSTerrainVariants] Terrain contains holes; retaining all terrain-hole variants: " + path);
                    return;
                }
        }
    }

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (!BuildPipeline.isBuildingPlayer || !stripForBuild || !IsTerrainShader(shader.name)) return;
        var alphaTest = new ShaderKeyword(shader, "_ALPHATEST_ON");
        int removed = 0;
        for (int i = data.Count - 1; i >= 0; i--)
            if (data[i].shaderKeywordSet.IsEnabled(alphaTest)) { data.RemoveAt(i); removed++; }
        if (removed != 0)
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null,
                "[VisionOSTerrainVariants] shader={0} pass={1} removed={2} retained={3}",
                shader.name, snippet.passName, removed, data.Count);
    }

    public static bool IsTerrainShader(string name) =>
        name == "Universal Render Pipeline/Terrain/Lit" ||
        name == "Hidden/Universal Render Pipeline/Terrain/Lit (Add Pass)" ||
        name == "Hidden/Universal Render Pipeline/Terrain/Lit (Base Pass)";
}
#endif
