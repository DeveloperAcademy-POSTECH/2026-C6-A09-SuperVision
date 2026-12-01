using System;
using UnityEngine;
using UnityEngine.Rendering;

// Positions come from Swift's movement guide. The animation is display-only.
internal sealed class ReachPathPreview : IDisposable
{
    const int MaxArrows = 32;
    const float LoopSeconds = 4f;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly Color IdleColor = new Color(.55f, .85f, .57f, .42f);
    static readonly Color HighlightColor = new Color(.82f, 1f, .73f, 1f);

    readonly Transform parent;
    readonly Material template;
    readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
    readonly MeshRenderer[] arrows = new MeshRenderer[MaxArrows];
    GameObject root;
    Mesh mesh;
    Material material;
    double shownAt;

    public Material Material => material;

    public ReachPathPreview(Transform parent, Material template)
    {
        this.parent = parent;
        this.template = template;
    }

    public void Present(ReachUnityPlatformBridge.Point[] path, Matrix4x4 anchor, Transform viewer, double now)
    {
        if (path == null || path.Length < 3 || path.Length > MaxArrows + 2 || viewer == null)
        {
            Hide();
            return;
        }

        EnsureRoot();
        if (!root.activeSelf)
        {
            shownAt = now;
            root.SetActive(true);
        }

        float head = Mathf.Repeat((float)(now - shownAt) / LoopSeconds, 1f);
        int count = path.Length - 2;
        for (int i = 0; i < count; i++)
        {
            var arrow = arrows[i] ?? (arrows[i] = CreateArrow(i));
            int sample = i + 1;
            if (path[sample - 1] == null || path[sample] == null || path[sample + 1] == null)
            {
                arrow.enabled = false;
                continue;
            }
            var center = WorldPoint(path[sample], anchor);
            var tangent = WorldPoint(path[sample + 1], anchor) - WorldPoint(path[sample - 1], anchor);
            var awayFromViewer = center - viewer.position;
            var screenDirection = Vector3.ProjectOnPlane(tangent, awayFromViewer);
            bool hasDirection = awayFromViewer.sqrMagnitude > 1e-6f && screenDirection.sqrMagnitude > 1e-8f;
            arrow.enabled = hasDirection;
            if (!hasDirection) continue;

            // Local +Y points along the screen projection of the 3D path.
            arrow.transform.SetPositionAndRotation(center, Quaternion.LookRotation(awayFromViewer, screenDirection));
            float offset = Mathf.Repeat(head - (float)i / count, 1f);
            float highlight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(offset / .24f));
            properties.SetColor(BaseColor, Color.Lerp(IdleColor, HighlightColor, highlight));
            arrow.SetPropertyBlock(properties);
        }
        for (int i = count; i < arrows.Length && arrows[i] != null; i++) arrows[i].enabled = false;
    }

    static Vector3 WorldPoint(ReachUnityPlatformBridge.Point point, Matrix4x4 anchor) =>
        anchor.MultiplyPoint3x4(new Vector3(point.x, point.y, -point.z));

    void EnsureRoot()
    {
        if (root != null) return;
        root = new GameObject("Reach path preview");
        root.transform.SetParent(parent, false);
        root.SetActive(false);
        // A 3 cm wide chevron. All markers share one mesh and material.
        mesh = new Mesh
        {
            name = "Reach path chevron",
            vertices = new[]
            {
                new Vector3(-.015f, -.006f, 0), new Vector3(0, .010f, 0), new Vector3(.015f, -.006f, 0),
                new Vector3(-.011f, -.010f, 0), new Vector3(0, .002f, 0), new Vector3(.011f, -.010f, 0)
            },
            triangles = new[] { 0, 1, 3, 1, 4, 3, 1, 2, 4, 2, 5, 4 }
        };
        material = new Material(template);
        material.SetFloat("_Surface", 1);
        material.SetFloat("_ZWrite", 0);
        material.SetFloat("_Cull", (float)CullMode.Off);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    MeshRenderer CreateArrow(int index)
    {
        var arrow = new GameObject($"Chevron {index + 1}");
        arrow.transform.SetParent(root.transform, false);
        arrow.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = arrow.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    public void Hide()
    {
        if (root != null && root.activeSelf) root.SetActive(false);
    }

    public void Dispose()
    {
        Hide();
        UnityEngine.Object.Destroy(root);
        UnityEngine.Object.Destroy(mesh);
        UnityEngine.Object.Destroy(material);
        root = null;
        mesh = null;
        material = null;
    }
}
