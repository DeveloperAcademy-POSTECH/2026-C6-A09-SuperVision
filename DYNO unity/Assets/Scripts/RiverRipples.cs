using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways, RequireComponent(typeof(Renderer))]
public sealed class RiverRipples : MonoBehaviour
{
    [SerializeField] Vector2 tiling = new Vector2(4f, 2f);
    [SerializeField, Range(0.05f, 1f)] float rippleSpeed = 0.55f;
    [SerializeField, Range(0f, 0.15f)] float rippleAmount = 0.035f;
    [SerializeField, Range(0f, 2f)] float normalStrength = 1.0f;
    [SerializeField, HideInInspector] Mesh sourceMesh;

    static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
    static readonly int BumpScale = Shader.PropertyToID("_BumpScale");
    static readonly int DetailMapST = Shader.PropertyToID("_DetailAlbedoMap_ST");
    static readonly int DetailNormalScale = Shader.PropertyToID("_DetailNormalMapScale");
    Renderer targetRenderer;
    MaterialPropertyBlock properties;
    MaterialPropertyBlock originalProperties;
    int lastRenderedFrame = -1;
#if UNITY_EDITOR
    double nextEditorUpdate;
#endif

    void OnEnable()
    {
        lastRenderedFrame = -1;
        targetRenderer = GetComponent<Renderer>();
        var meshFilter = GetComponent<MeshFilter>();
        if (meshFilter)
        {
            var mesh = meshFilter.sharedMesh;
            if (mesh && (mesh.hideFlags & HideFlags.DontSave) == 0) sourceMesh = mesh;
#if UNITY_EDITOR
            if (!sourceMesh) sourceMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/CodexRiver/RiverSurface.asset");
#endif
            if ((!mesh || (mesh.hideFlags & HideFlags.DontSave) != 0) && sourceMesh) meshFilter.sharedMesh = sourceMesh;
        }
        if (Mathf.Approximately(normalStrength, 0.75f)) normalStrength = 1.0f;
        // Migrate the earlier river UV proportions that stretched the ripples into lines.
        if (tiling == new Vector2(2f, 5f)) tiling = new Vector2(4f, 2f);
        if (Mathf.Approximately(rippleSpeed, 0.32f)) rippleSpeed = 0.55f;
        properties = new MaterialPropertyBlock();
        originalProperties = new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(originalProperties);
#if UNITY_EDITOR
        EditorApplication.update += UpdateInEditor;
#endif
        ApplyRipples();
    }

    void OnWillRenderObject()
    {
        // URP invokes this only for cameras that render the water. Absolute time
        // resumes the same wave phase after culling, without simulating hidden frames.
        if (!isActiveAndEnabled || targetRenderer == null || !targetRenderer.enabled || targetRenderer.forceRenderingOff) return;
        if (Application.isPlaying && lastRenderedFrame == Time.frameCount) return;
        ApplyRipples();
        lastRenderedFrame = Time.frameCount;
    }

#if UNITY_EDITOR
    void UpdateInEditor()
    {
        if (Application.isPlaying || !isActiveAndEnabled || targetRenderer == null || !targetRenderer.enabled ||
            !targetRenderer.isVisible || EditorApplication.timeSinceStartup < nextEditorUpdate) return;
        nextEditorUpdate = EditorApplication.timeSinceStartup + 1.0 / 15.0;
        ApplyRipples();
        SceneView.RepaintAll();
    }
#endif

    void ApplyRipples() => ApplyRipplesAt(Time.realtimeSinceStartupAsDouble);

    void ApplyRipplesAt(double time)
    {
        if (!targetRenderer) return;
        float phase = (float)(time * rippleSpeed);
        targetRenderer.GetPropertyBlock(properties);
        // Move the primary normal slowly in one direction without reversing the whole surface.
        float mainU = Mathf.Repeat(phase * 0.018f, 1f);
        float mainV = Mathf.Repeat(phase * 0.032f, 1f);
        properties.SetVector(BaseMapST, new Vector4(tiling.x, tiling.y, mainU, mainV));
        properties.SetFloat(BumpScale, normalStrength * (1f + 0.24f * Mathf.Sin(phase)));
        var material = targetRenderer.sharedMaterial;
        // The authored water has no detail keyword. Preserve support for future detail
        // materials, but avoid calculating values the current shader never samples.
        if (material != null && (material.IsKeywordEnabled("_DETAIL_MULX2") || material.IsKeywordEnabled("_DETAIL_SCALED")))
        {
            float du = Mathf.Repeat(-phase * 0.012f + Mathf.Sin(phase * 0.72f) * rippleAmount * 1.35f, 1f);
            float dv = Mathf.Repeat(phase * 0.018f + Mathf.Cos(phase * 0.61f + 0.7f) * rippleAmount * 1.15f, 1f);
            properties.SetVector(DetailMapST, new Vector4(1.55f, -1.25f, du, dv));
            properties.SetFloat(DetailNormalScale, 0.55f * (1f + 0.45f * Mathf.Sin(phase * 0.76f + 1.1f)));
        }
        targetRenderer.SetPropertyBlock(properties);
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= UpdateInEditor;
#endif
        if (targetRenderer && originalProperties != null)
            targetRenderer.SetPropertyBlock(originalProperties.isEmpty ? null : originalProperties);
    }
}
