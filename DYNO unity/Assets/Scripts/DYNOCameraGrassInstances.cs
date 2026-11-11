using System;
using System.Collections.Generic;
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
    [Tooltip("Combine visible clusters sharing a mesh after the original culling and LOD selection. Disable for A/B profiling.")]
    public bool combineVisibleClusters = true;
    public bool Visible { get; set; } = true;
    public struct RenderStats { public int clusters, instances, draws; }
    RenderStats gameStats;
    int gameStatsFrame = -2;
    // Update runs before camera rendering; the preceding frame is also a valid sample.
    public RenderStats LastGameStats => Visible && isActiveAndEnabled && Time.frameCount - gameStatsFrame <= 1 ? gameStats : default;
    readonly Plane[] planes = new Plane[6];
    Matrix4x4[][] worldMatrices;
    Bounds[] worldBounds;
    Matrix4x4 previousWorld;
    bool cached;
    Cluster[] cachedClusters;
    readonly Dictionary<Mesh, MeshBatch> batches = new Dictionary<Mesh, MeshBatch>();
    MeshBatch[] nearBatches, farBatches;
    const int BatchLimit = 1023;

    sealed class MeshBatch
    {
        public int capacity, count;
        public Matrix4x4[][] pages;
        public void Allocate()
        {
            pages = new Matrix4x4[(capacity + BatchLimit - 1) / BatchLimit][];
            for (int i = 0; i < pages.Length; i++)
                pages[i] = new Matrix4x4[Mathf.Min(BatchLimit, capacity - i * BatchLimit)];
        }
        public void Append(Matrix4x4[] source)
        {
            int copied = 0;
            while (copied < source.Length)
            {
                int page = count / BatchLimit, offset = count % BatchLimit;
                int length = Mathf.Min(source.Length - copied, pages[page].Length - offset);
                Array.Copy(source, copied, pages[page], offset, length);
                count += length; copied += length;
            }
        }
    }

    MeshBatch Reserve(Mesh mesh, int count)
    {
        if (mesh == null) return null;
        if (!batches.TryGetValue(mesh, out var batch)) batches.Add(mesh, batch = new MeshBatch());
        batch.capacity += count;
        return batch;
    }

    void RebuildBatches()
    {
        batches.Clear();
        nearBatches = new MeshBatch[clusters.Length];
        farBatches = new MeshBatch[clusters.Length];
        for (int i = 0; i < clusters.Length; i++)
        {
            var c = clusters[i];
            if (c == null || c.mesh == null || c.matrices == null) continue;
            nearBatches[i] = Reserve(c.mesh, c.matrices.Length);
            farBatches[i] = c.lod1Mesh != null && c.lod1Mesh != c.mesh
                ? Reserve(c.lod1Mesh, c.matrices.Length) : nearBatches[i];
        }
        foreach (var batch in batches.Values) batch.Allocate();
    }

    void OnValidate() { cached = false; worldMatrices = null; }
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Draw; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Draw; gameStats = default; }
    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (camera != null && camera.cameraType == CameraType.Game) { gameStats = default; gameStatsFrame = Time.frameCount; }
        if (!Visible || !isActiveAndEnabled || camera == null || material == null || clusters == null || !SystemInfo.supportsInstancing) return;
        if (camera.cameraType != CameraType.Game && !(renderInSceneView && camera.cameraType == CameraType.SceneView)) return;
        if ((camera.cullingMask & (1 << gameObject.layer)) == 0) return;
        // Serialized matrices are authored world coordinates. Only the environment parent
        // moves at runtime; cache transformed batches across cameras and unchanged frames.
        var world = transform.parent ? transform.parent.localToWorldMatrix : Matrix4x4.identity;
        if (worldMatrices == null || worldMatrices.Length != clusters.Length || cachedClusters != clusters)
        {
            worldMatrices = new Matrix4x4[clusters.Length][]; worldBounds = new Bounds[clusters.Length]; cached = false;
            cachedClusters = clusters;
            RebuildBatches();
        }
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
        // Alpha-clipped grass writes depth. Keep separately sorted submissions if a
        // future material uses transparent blending instead.
        bool combine = combineVisibleClusters && material.renderQueue <= (int)RenderQueue.GeometryLast;
        foreach (var batch in batches.Values) batch.count = 0;
        var stats = new RenderStats();
        var cameraPosition = camera.transform.position;
        for (int i = 0; i < clusters.Length; i++)
        {
            var c = clusters[i];
            if (c == null || c.mesh == null || c.matrices == null || c.matrices.Length == 0 || !GeometryUtility.TestPlanesAABB(planes,worldBounds[i])) continue;
            bool far = c.lod1Mesh != null && (cameraPosition - worldBounds[i].center).sqrMagnitude > lod1Distance * lod1Distance;
            stats.clusters++; stats.instances += c.matrices.Length;
            if (combine) (far ? farBatches[i] : nearBatches[i]).Append(worldMatrices[i]);
            else
            {
                Graphics.DrawMeshInstanced(far ? c.lod1Mesh : c.mesh,0,material,worldMatrices[i],c.matrices.Length,null,ShadowCastingMode.Off,true,gameObject.layer,camera,LightProbeUsage.Off);
                stats.draws++;
            }
        }
        if (combine)
            foreach (var pair in batches)
                for (int start = 0; start < pair.Value.count; start += BatchLimit)
                {
                    int count = Mathf.Min(BatchLimit, pair.Value.count - start);
                    Graphics.DrawMeshInstanced(pair.Key,0,material,pair.Value.pages[start / BatchLimit],count,null,ShadowCastingMode.Off,true,gameObject.layer,camera,LightProbeUsage.Off);
                    stats.draws++;
                }
        if (camera.cameraType == CameraType.Game) gameStats = stats;
    }
}
