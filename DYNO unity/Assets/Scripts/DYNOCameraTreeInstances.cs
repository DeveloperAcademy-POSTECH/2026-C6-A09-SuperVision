using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Keeps the authored tree objects (and their colliders/visibility controls) intact,
// while submitting identical meshes and materials together at runtime.
[ExecuteAlways]
public sealed class DYNOCameraTreeInstances : MonoBehaviour
{
    // Retained for compatibility with existing serialized scenes.
    [Serializable] public struct TreeInstance { public Vector3 position; public float rotationY; public float scale; }
    public Mesh mesh;
    public Material barkMaterial;
    public Material leavesMaterial;
    public TreeInstance[] instances;
    public bool renderInSceneView = true;

    sealed class Group
    {
        public Mesh mesh;
        public Material[] materials;
        public int layer;
        public ShadowCastingMode shadows;
        public bool receiveShadows;
        public readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
        public Matrix4x4[] matrices;
    }
    readonly List<Group> groups = new List<Group>();
    readonly Dictionary<MeshRenderer, bool> originalForceOff = new Dictionary<MeshRenderer, bool>();

    void OnEnable()
    {
        if (!Application.isPlaying || !SystemInfo.supportsInstancing || transform.parent == null) return;
        foreach (Transform child in transform.parent)
        {
            if (!child.name.StartsWith("tree_01_fuller", StringComparison.Ordinal) &&
                !child.name.StartsWith("tree_02", StringComparison.Ordinal)) continue;
            foreach (var renderer in child.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                var sourceMesh = filter != null ? filter.sharedMesh : null;
                var materials = renderer.sharedMaterials;
                if (!sourceMesh || materials.Length != sourceMesh.subMeshCount || materials.Length == 0) continue;
                bool supported = true;
                foreach (var material in materials) if (!material || !material.enableInstancing) supported = false;
                if (!supported || renderer.forceRenderingOff) continue;
                Group group = null;
                foreach (var candidate in groups)
                {
                    if (candidate.mesh != sourceMesh || candidate.layer != renderer.gameObject.layer ||
                        candidate.shadows != renderer.shadowCastingMode || candidate.receiveShadows != renderer.receiveShadows ||
                        candidate.materials.Length != materials.Length) continue;
                    bool same = true;
                    for (int i = 0; i < materials.Length; i++) if (candidate.materials[i] != materials[i]) same = false;
                    if (same) { group = candidate; break; }
                }
                if (group == null)
                {
                    group = new Group { mesh = sourceMesh, materials = materials, layer = renderer.gameObject.layer,
                        shadows = renderer.shadowCastingMode, receiveShadows = renderer.receiveShadows };
                    groups.Add(group);
                }
                group.renderers.Add(renderer);
            }
        }
        // A lone mesh has no batching benefit: leave it on its ordinary renderer.
        foreach (var group in groups)
        {
            if (group.renderers.Count < 2 || group.renderers.Count > 1023) continue;
            group.matrices = new Matrix4x4[group.renderers.Count];
            foreach (var renderer in group.renderers)
            {
                originalForceOff.Add(renderer, renderer.forceRenderingOff);
                renderer.forceRenderingOff = true;
            }
        }
        RenderPipelineManager.beginCameraRendering += Draw;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Draw;
        foreach (var item in originalForceOff) if (item.Key != null) item.Key.forceRenderingOff = item.Value;
        originalForceOff.Clear();
        groups.Clear();
    }

    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!isActiveAndEnabled || !camera || (camera.cameraType != CameraType.Game &&
            !(renderInSceneView && camera.cameraType == CameraType.SceneView))) return;
        foreach (var group in groups)
        {
            if (group.matrices == null || (camera.cullingMask & (1 << group.layer)) == 0) continue;
            int count = 0;
            foreach (var renderer in group.renderers)
                if (renderer && renderer.enabled && renderer.gameObject.activeInHierarchy)
                    group.matrices[count++] = renderer.localToWorldMatrix;
            if (count == 0) continue;
            for (int submesh = 0; submesh < group.materials.Length; submesh++)
                Graphics.DrawMeshInstanced(group.mesh, submesh, group.materials[submesh], group.matrices, count,
                    null, group.shadows, group.receiveShadows, group.layer, camera, LightProbeUsage.BlendProbes);
        }
    }
}
