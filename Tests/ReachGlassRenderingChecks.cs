#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
// Isolated URP verification entry point. Does not change the product pipeline assets.
public static class ReachGlassRenderingChecks {
    public static void Run() {
        try {
            var renderer=ScriptableObject.CreateInstance<UniversalRendererData>();
            var pipeline=UniversalRenderPipelineAsset.Create(renderer);
            GraphicsSettings.defaultRenderPipeline=pipeline;QualitySettings.renderPipeline=pipeline;
            const string graph="Assets/Resources/ReachProgress/ReachGlassPanel.shadergraph";
            AssetDatabase.ImportAsset(graph,ImportAssetOptions.ForceSynchronousImport);
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(graph);
            if(shader==null)throw new Exception("Glass Shader Graph failed to import");
            var material=new Material(shader);ShaderUtil.CompilePass(material,0,true);
            if(ShaderUtil.ShaderHasError(shader)) {
                foreach(var message in ShaderUtil.GetShaderMessages(shader))Debug.LogError(message.message);
                throw new Exception("Glass Shader Graph compilation errors");
            }
            const string path="Assets/Resources/ReachProgress/ReachGlassPanel.mat";
            var existing=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(existing==null)AssetDatabase.CreateAsset(material,path);
            else {existing.shader=shader;EditorUtility.SetDirty(existing);UnityEngine.Object.DestroyImmediate(material);}
            AssetDatabase.SaveAssets();
            using(var panel=new ReachSpatialProgress(null,new ReachSpatialProgressStyle())) {
                var point=new ReachUnityPlatformBridge.Point(new Vector3(0,0,-1));
                panel.Apply(new ReachSpatialProgressState{visible=true,stage=0,instruction="공을 눈으로 따라가세요.",anchor=point,instructionAnchor=point},Matrix4x4.identity);
                var image=panel.Root.transform.Find("Figma glass panel").GetComponent<UnityEngine.UI.Image>();
                if(image.material.shader!=shader||image.type!=UnityEngine.UI.Image.Type.Simple)throw new Exception("Production panel is not using Shader Graph");
            }
            Debug.Log("GLASS GRAPH PASS: URP Canvas shader imported, compiled and bound to production panel");
            ReachSpatialProgressRenderingChecks.Run();
        } catch(Exception e) {Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
