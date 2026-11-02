#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb
{
    // Static worn chalk on the actual top/front junction; independent of hold VFX.
    public sealed class SummitEdgeView : MonoBehaviour
    {
        Mesh mesh;
        Material material;
        public void Build(Vector3 a, Vector3 b, float frontSlopeY)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 s, float start, float end)
            {
                vertices.AddRange(new[] { p, q, r, p, r, s });
                uv.AddRange(new[] { new Vector2(start, 0), new Vector2(end, 0), new Vector2(end, 1),
                    new Vector2(start, 0), new Vector2(end, 1), new Vector2(start, 1) });
            }
            float Width(float t) => .018f + .006f * Mathf.Sin(t * 27) + .003f * Mathf.Sin(t * 71 + 2);
            // Continuous soft bands wrap the corner. Fragment noise supplies irregular powder,
            // rather than repeated gaps/triangles that resemble teeth along the rim.
            for (int i = 0; i < 100; i++)
            {
                float t = i / 100f, next = (i + 1) / 100f;
                var p = Vector3.Lerp(a, b, t); var q = Vector3.Lerp(a, b, next);
                float w = Width(t), v = Width(next);
                Quad(p + Vector3.up * .002f, q + Vector3.up * .002f,
                    q + new Vector3(0, .002f, v), p + new Vector3(0, .002f, w), t, next);
                Quad(p + Vector3.back * .003f, q + Vector3.back * .003f,
                    q + new Vector3(0, -v, -v * frontSlopeY - .003f),
                    p + new Vector3(0, -w, -w * frontSlopeY - .003f), t, next);
            }
            mesh = new Mesh { name = "Worn summit chalk" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv);
            var triangles = new int[vertices.Count];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
            mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            material = new Material(Resources.Load<Shader>("SummitChalk"));
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        public void SetReveal(float value) { if (material != null) material.SetFloat("_Reveal", value); }
        void OnDestroy() { if (mesh != null) Destroy(mesh); if (material != null) Destroy(material); }
    }
}
#endif
