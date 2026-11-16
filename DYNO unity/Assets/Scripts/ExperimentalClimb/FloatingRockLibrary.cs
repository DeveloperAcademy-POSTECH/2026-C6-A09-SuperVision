#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperVision.ExperimentalClimb
{
    // Each authored mesh is expressed in metres about its facet's first grip.
    internal static class FloatingRockLibrary
    {
        public static Mesh Assemble(FloatingDemoCourse route, string stage)
        {
            var positions = new List<Vector3>();
            var colors = new List<Color>();
            var indices = new List<int>();
            var boundaries = new HashSet<int>();
            foreach (var pair in route.PersonalizedTransitions) boundaries.Add(pair.B);

            for (int i = 0; i < route.Facets.Count; i++)
            {
                var facet = route.Facets[i];
                string key = $"FloatingRocks/{stage}{i:D2}";
                var rock = Resources.Load<Mesh>(key);
                if (!rock) throw new InvalidOperationException($"Missing authored rock {key}");

                int first = facet.First;
                int next = first + facet.Count;
                float bottom = boundaries.Contains(first) ? GapCenter(route, first) + .005f : float.NegativeInfinity;
                float top = boundaries.Contains(next) ? GapCenter(route, next) - .005f : float.PositiveInfinity;
                int offset = positions.Count;
                Vector3 anchor = route[first].position;
                // Submesh 0 is the host rock, submesh 1 contains the fitted hold backings.
                // Only the host silhouette is cut at the midpoint of a personalized jump.
                // A backing may extend up to its own hold edge across that artificial plane.
                int bodyVertices = rock.GetSubMesh(0).vertexCount;
                var vertices = rock.vertices;
                for (int vertex = 0; vertex < vertices.Length; vertex++)
                {
                    Vector3 point = anchor + vertices[vertex];
                    if (vertex < bodyVertices) point.y = Mathf.Clamp(point.y, bottom, top);
                    positions.Add(point);
                }
                colors.AddRange(rock.colors);
                var triangles = rock.triangles;
                for (int j = 0; j < triangles.Length; j += 3)
                {
                    int a = offset + triangles[j], b = offset + triangles[j+1], c = offset + triangles[j+2];
                    if (Vector3.Cross(positions[b]-positions[a], positions[c]-positions[a]).sqrMagnitude < 1e-16f) continue;
                    indices.Add(a); indices.Add(b); indices.Add(c);
                }
            }

            var mesh = new Mesh { name = $"Authored floating rocks - {stage}" };
            if (positions.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(positions);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static float GapCenter(FloatingDemoCourse route, int next)
        {
            return (route[next-1].position.y + route[next].position.y) * .5f;
        }

        static readonly List<Renderer> stoneRenderers = new List<Renderer>();
        static int textureTiling = 4;
        public static void SetTextureTiling(int value)
        {
            value = value == 1 || value == 2 ? value : 4;
            if (textureTiling == value) return;
            textureTiling = value;
            for (int i = stoneRenderers.Count - 1; i >= 0; i--)
            {
                var renderer = stoneRenderers[i];
                if (!renderer) { stoneRenderers.RemoveAt(i); continue; }
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetFloat("_TextureTiling", textureTiling);
                block.SetFloat("_RockUVTiling", textureTiling);
                renderer.SetPropertyBlock(block);
            }
        }
        public static void ApplyTutorialTiling(Renderer renderer)
        {
            if (!stoneRenderers.Contains(renderer)) stoneRenderers.Add(renderer);
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetFloat("_RockUVTiling", textureTiling);
            renderer.SetPropertyBlock(block);
        }
        public static void ApplyStone(Renderer renderer)
        {
            if (!stoneRenderers.Contains(renderer)) stoneRenderers.Add(renderer);
            var stone = Resources.Load<Texture2D>("FloatingRocks/Stone");
            if (!stone) throw new InvalidOperationException("Missing floating rock albedo");
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetTexture("_BaseMap", stone);
            // Four repeats per metre quarter the original grain size on nearby tutorial rocks.
            block.SetFloat("_TextureTiling", textureTiling);
                block.SetFloat("_RockUVTiling", textureTiling);
            block.SetFloat("_NormalStrength", 0f);
            renderer.SetPropertyBlock(block);
        }
    }
}
#endif
