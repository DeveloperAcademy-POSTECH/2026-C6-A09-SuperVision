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
        public float Opacity { get; private set; }

        public static float Reveal(float ascent, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, Mathf.Max(start + .001f, end), ascent));

        // Also applied to the authored materials at import, so the transparent normal-map
        // variant is referenced by build assets rather than only enabled dynamically.
        public static void ConfigureFadeMaterial(Material material)
        {
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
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
                renderer.sharedMaterials = clones;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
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
            foreach (var renderer in renderers) renderer.enabled = Opacity > .001f;
        }

        void OnDestroy()
        {
            foreach (var material in materials)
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
