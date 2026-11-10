using System;
using UnityEngine;
using UnityEngine.Rendering;

// Draws fixed, precomputed clusters; no individual grass GameObjects are created.
[ExecuteAlways]
public sealed class DYNOCameraGrassInstances : MonoBehaviour
{
    [Serializable] public class Cluster { public Mesh mesh; public Mesh lod1Mesh; public Matrix4x4[] matrices; public Bounds bounds; }
    public Material material;
    public Cluster[] clusters;
    public bool renderInSceneView = true;
    public float lod1Distance = 5f;
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Draw; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Draw; }
    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!isActiveAndEnabled || camera == null || material == null || clusters == null || !SystemInfo.supportsInstancing) return;
        if (camera.cameraType != CameraType.Game && !(renderInSceneView && camera.cameraType == CameraType.SceneView)) return;
        var planes=GeometryUtility.CalculateFrustumPlanes(camera);
        foreach (var c in clusters)
        {
            if (c == null || c.mesh == null || c.matrices == null || c.matrices.Length == 0 || !GeometryUtility.TestPlanesAABB(planes,c.bounds)) continue;
            var mesh = c.lod1Mesh != null && (camera.transform.position - c.bounds.center).sqrMagnitude > lod1Distance * lod1Distance ? c.lod1Mesh : c.mesh;
            Graphics.DrawMeshInstanced(mesh,0,material,c.matrices,c.matrices.Length,null,ShadowCastingMode.Off,true,gameObject.layer,camera,LightProbeUsage.Off);
        }
    }
}
