#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using UnityEngine;
namespace SuperVision.MountainMinimap
{
    // Display-space geometry: +Y up, +Z toward the viewer. Not XR/world positions.
    [Serializable] public sealed class MountainMapGeometry
    {
        public int version = 1;
        public Vector3[] vertices;
        public int[] triangles;
        public Vector3[] route;
        public static MountainMapGeometry Create()
        {
            const int sides = 12, rings = 5;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int r = 0; r < rings; r++)
            {
                float t = r / (float)rings;
                for (int s = 0; s < sides; s++)
                {
                    float angle = s * 2 * Mathf.PI / sides;
                    float radius = (1 - t) * (.86f + .09f * Mathf.Cos(s * 2.3f));
                    vertices.Add(new Vector3(Mathf.Sin(angle) * radius, t * 1.5f, Mathf.Cos(angle) * radius * .65f));
                }
            }
            int peak = vertices.Count; vertices.Add(new Vector3(0, 1.5f, 0));
            for (int r = 0; r < rings - 1; r++)
                for (int s = 0; s < sides; s++)
                {
                    int a = r * sides + s, b = r * sides + (s + 1) % sides, c = a + sides, d = b + sides;
                    triangles.AddRange(new[] { a, b, c, b, d, c });
                }
            for (int s = 0; s < sides; s++) triangles.AddRange(new[] { (rings-1)*sides+s, (rings-1)*sides+(s+1)%sides, peak });
            // Route follows mesh edges on the visible face; it is a progress illustration,
            // not the actual hold layout. Slight outward offset prevents z-fighting.
            var route = new List<Vector3>();
            foreach (int i in new[] { 1, 12, 13, 24, 36, 37, 48, peak })
                route.Add(vertices[i] + new Vector3(0, .012f, .025f));
            return new MountainMapGeometry { vertices = vertices.ToArray(), triangles = triangles.ToArray(), route = route.ToArray() };
        }
        public Vector3 PointAt(float progress)
        {
            if (route == null || route.Length < 2) throw new InvalidOperationException("Minimap route missing");
            float total = 0;
            for (int i = 1; i < route.Length; i++) total += Vector3.Distance(route[i-1], route[i]);
            float remaining = Mathf.Clamp01(progress) * total;
            for (int i = 1; i < route.Length; i++) {
                float length = Vector3.Distance(route[i-1], route[i]);
                if (remaining <= length) return Vector3.Lerp(route[i-1], route[i], length > 0 ? remaining/length : 0);
                remaining -= length;
            }
            return route[route.Length-1];
        }
    }
    public readonly struct MountainMapProgress
    {
        public readonly bool valid;
        public readonly float height, goal, fraction;
        public MountainMapProgress(float current, float target)
        {
            valid = !float.IsNaN(current) && !float.IsInfinity(current) && !float.IsNaN(target) && !float.IsInfinity(target) && target > 0;
            goal = valid ? target : 0; height = valid ? Mathf.Clamp(current, 0, target) : 0;
            fraction = valid ? height / goal : 0;
        }
    }
}
#endif
