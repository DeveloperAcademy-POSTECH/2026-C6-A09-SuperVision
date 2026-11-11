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
    public bool Visible { get; set; } = true;
    readonly Plane[] planes = new Plane[6];
    Matrix4x4[][] worldMatrices;
    Bounds[] worldBounds;
    Matrix4x4 previousWorld;
    bool cached;
    void OnValidate() { cached = false; worldMatrices = null; }
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Draw; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Draw; }
    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!Visible || !isActiveAndEnabled || camera == null || material == null || clusters == null || !SystemInfo.supportsInstancing) return;
        if (camera.cameraType != CameraType.Game && !(renderInSceneView && camera.cameraType == CameraType.SceneView)) return;
        // Serialized matrices are authored world coordinates. Only the environment parent
        // moves at runtime; cache transformed batches across cameras and unchanged frames.
        var world = transform.parent ? transform.parent.localToWorldMatrix : Matrix4x4.identity;
        if (worldMatrices == null || worldMatrices.Length != clusters.Length)
        { worldMatrices = new Matrix4x4[clusters.Length][]; worldBounds = new Bounds[clusters.Length]; cached = false; }
        if (!cached || world != previousWorld)
        {
            for (int i = 0; i < clusters.Length; i++)
            {
                var c = clusters[i];
                if (c == null || c.matrices == null) continue;
                if (worldMatrices[i] == null || worldMatrices[i].Length != c.matrices.Length)
                    worldMatrices[i] = new Matrix4x4[c.matrices.Length];
                for (int j = 0; j < c.matrices.Length; j++) worldMatrices[i][j] = world * c.matrices[j];
                var e = c.bounds.extents;
                var x = world.MultiplyVector(new Vector3(e.x,0,0));
                var y = world.MultiplyVector(new Vector3(0,e.y,0));
                var z = world.MultiplyVector(new Vector3(0,0,e.z));
                worldBounds[i] = new Bounds(world.MultiplyPoint3x4(c.bounds.center), 2 * new Vector3(
                    Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
                    Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),
                    Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z)));
            }
            previousWorld = world; cached = true;
        }
        GeometryUtility.CalculateFrustumPlanes(camera, planes);
        for (int i = 0; i < clusters.Length; i++)
        {
            var c = clusters[i];
            if (c == null || c.mesh == null || c.matrices == null || c.matrices.Length == 0 || !GeometryUtility.TestPlanesAABB(planes,worldBounds[i])) continue;
            var mesh = c.lod1Mesh != null && (camera.transform.position - worldBounds[i].center).sqrMagnitude > lod1Distance * lod1Distance ? c.lod1Mesh : c.mesh;
            Graphics.DrawMeshInstanced(mesh,0,material,worldMatrices[i],c.matrices.Length,null,ShadowCastingMode.Off,true,gameObject.layer,camera,LightProbeUsage.Off);
        }
    }
}
