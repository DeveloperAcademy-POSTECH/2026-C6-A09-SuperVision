#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperVision.CourseStart
{
    /// <summary>Distant decorative scenery; independent of holds, collisions and reach data.</summary>
    [DisallowMultipleComponent]
    public sealed class SkyIslandBackdrop : MonoBehaviour
    {
        [Tooltip("Normalized rope ascent. Start after the forest is obscured; finish as the EXR sky clears.")]
        [Range(0, 1)] public float revealStart = .5f;
        [Range(0, 1)] public float revealEnd = .95f;

        readonly List<Material> materials = new List<Material>();
        readonly List<Color> baseColors = new List<Color>();
        Renderer[] renderers;
        readonly List<Renderer> fadeDepthRenderers = new List<Renderer>();
        readonly List<Material> fadeDepthMaterials = new List<Material>();
        public float Opacity { get; private set; }

        public static float Reveal(float ascent, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, Mathf.Max(start + .001f, end), ascent));

        // Also applied to the authored materials at import, so the transparent normal-map
        // variant is referenced by build assets rather than only enabled dynamically.
        public static void ConfigureFadeMaterial(Material material, bool writesDepth = true)
        {
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            // Keep normal front/back occlusion even when the island has finished fading.
            material.SetFloat("_ZWrite", writesDepth ? 1 : 0);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        void Prepare()
        {
            if (renderers != null) return;
            renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                var clones = renderer.sharedMaterials;
                for (int i = 0; i < clones.Length; i++)
                {
                    var material = new Material(clones[i]);
                    clones[i] = material;
                    materials.Add(material);
                    baseColors.Add(material.GetColor("_BaseColor"));
                    ConfigureFadeMaterial(material);
                }
                CreateFadeDepthRenderer(renderer, clones);
                renderer.sharedMaterials = clones;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        void CreateFadeDepthRenderer(Renderer colorRenderer, Material[] colorMaterials)
        {
            // These imported islands are static meshes. Reserve only their nearest surface
            // before blending, so back faces cannot accumulate through the half-faded front.
            var filter = colorRenderer.GetComponent<MeshFilter>();
            var shader = Resources.Load<Shader>("SkyIslandDepth");
            if (filter == null || filter.sharedMesh == null || shader == null)
                throw new System.InvalidOperationException("Sky islands require a static mesh and SkyIslandDepth shader.");
            var root = new GameObject("Sky island fade depth");
            root.layer = colorRenderer.gameObject.layer;
            root.transform.SetParent(colorRenderer.transform, false);
            root.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var depthRenderer = root.AddComponent<MeshRenderer>();
            var depthMaterials = new Material[colorMaterials.Length];
            for (int i = 0; i < depthMaterials.Length; i++)
            {
                var depth = new Material(shader);
                if (colorMaterials[i].HasProperty("_Cull")) depth.SetFloat("_Cull", colorMaterials[i].GetFloat("_Cull"));
                depthMaterials[i] = depth;
                fadeDepthMaterials.Add(depth);
            }
            depthRenderer.sharedMaterials = depthMaterials;
            depthRenderer.shadowCastingMode = ShadowCastingMode.Off;
            depthRenderer.receiveShadows = false;
            depthRenderer.enabled = false;
            fadeDepthRenderers.Add(depthRenderer);
        }

        public void SetAscent(float ascent)
        {
            Prepare();
            Opacity = Reveal(ascent, revealStart, revealEnd);
            for (int i = 0; i < materials.Count; i++)
            {
                var color = baseColors[i];
                color.a *= Opacity;
                materials[i].SetColor("_BaseColor", color);
            }
            bool visible = Opacity > .001f;
            foreach (var renderer in renderers) renderer.enabled = visible;
            // At full opacity the colour pass alone writes correct depth; no extra draw.
            bool fading = visible && Opacity < 1f;
            foreach (var renderer in fadeDepthRenderers) renderer.enabled = fading;
        }

        void OnDestroy()
        {
            ReleaseMaterials(materials);
            ReleaseMaterials(fadeDepthMaterials);
        }

        static void ReleaseMaterials(List<Material> owned)
        {
            foreach (var material in owned)
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) { DestroyImmediate(material); continue; }
#endif
                Destroy(material);
            }
        }
    }
}
#endif
