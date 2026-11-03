#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb
{
    public sealed class ClimbGroundView : MonoBehaviour
    {
        public ClimbGroundMesh.Result Geometry { get; private set; }
        public bool IsVisible => terrain != null && terrain.enabled;
        public Material GroundMaterial { get; private set; }
        Material rubbleMaterial;
        MeshRenderer terrain, foundation, stones;

        public void Build(int seed, ClimbGroundStyle style, Vector3[] baseRim, float rearDepth, Material cliffMaterial)
        {
            var shader = Resources.Load<Shader>("GroundSurface");
            if (shader == null) throw new System.InvalidOperationException("Resources/GroundSurface shader missing");
            Geometry = ClimbGroundMesh.Build(seed, style, baseRim, rearDepth);
            GroundMaterial = new Material(shader);
            GroundMaterial.SetTexture("_BaseMap", cliffMaterial.GetTexture("_BaseMap"));
            rubbleMaterial = new Material(cliffMaterial);
            rubbleMaterial.SetColor("_BaseColor", new Color(.68f, .66f, .57f));
            rubbleMaterial.SetFloat("_NormalStrength", .12f);
            terrain = Add(Geometry.Terrain, GroundMaterial);
            // The backdrop owns this shared material; only our two copies are destroyed here.
            foundation = Add(Geometry.Foundation, cliffMaterial);
            stones = Add(Geometry.Stones, rubbleMaterial);
            SetAppearance(0, 1);
        }

        MeshRenderer Add(Mesh mesh, Material material)
        {
            var obj = new GameObject(mesh.name);
            obj.transform.SetParent(transform, false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        public void SetAppearance(float reveal, float opacity)
        {
            if (GroundMaterial == null) return;
            ApplyMaterial(GroundMaterial, reveal, opacity);
            ApplyMaterial(rubbleMaterial, reveal, opacity);
            terrain.enabled = foundation.enabled = stones.enabled = opacity > .001f && reveal > .001f;
        }

        static void ApplyMaterial(Material material, float reveal, float opacity)
        {
            material.SetFloat("_Reveal", reveal);
            material.SetFloat("_Opacity", opacity);
            material.SetFloat("_ZWrite", opacity >= .999f ? 1 : 0);
            material.renderQueue = opacity >= .999f ? 2000 : 3000;
        }

        void OnDestroy()
        {
            if (Geometry != null)
            {
                Destroy(Geometry.Terrain);
                Destroy(Geometry.Foundation);
                Destroy(Geometry.Stones);
            }
            if (GroundMaterial != null) Destroy(GroundMaterial);
            if (rubbleMaterial != null) Destroy(rubbleMaterial);
        }
    }
}
#endif
