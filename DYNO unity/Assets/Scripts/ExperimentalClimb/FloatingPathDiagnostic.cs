#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using System.Collections.Generic;

namespace SuperVision.ExperimentalClimb
{
    // Course-space overlays. The white point projects applied world movement onto
    // the same XY drawing plane as the camera path, including launcher flight.
    [DefaultExecutionOrder(100)]
    public sealed class FloatingPathDiagnostic : MonoBehaviour
    {
        const float PathDepth = .30f;
        ExperimentalClimbRun run;
        GameObject drawing;
        Transform marker;
        Vector2 origin;
        Material faceMaterial, pathMaterial, markerMaterial, freeMaterial, edgeMaterial, traceMaterial;
        Mesh corridorMesh;
        LineRenderer trail, activeBand;
        readonly List<Vector3> history = new();
        float previousHeight;

        public void Initialize(ExperimentalClimbRun owner, FloatingDemoCourse course)
        {
            run = owner;
            origin = course.Faces[0].PathStart;
            drawing = new GameObject("Climbing faces and camera path");
            drawing.transform.SetParent(run.MovingRoot, false);
            var shader = Resources.Load<Shader>("ClimbPathDebug");
            faceMaterial = new Material(shader) { color = new Color(1, .78f, .12f, .8f) };
            pathMaterial = new Material(shader) { color = new Color(0, 1, .9f, .9f) };
            markerMaterial = new Material(shader) { color = Color.white };
            freeMaterial = new Material(shader) { color = new Color(0, .85f, .7f, .10f) };
            edgeMaterial = new Material(shader) { color = new Color(1, .45f, .05f, .16f) };
            traceMaterial = new Material(shader) { color = new Color(1, .25f, .85f, .95f) };
            DrawCorridor(course);
            trail = Line("Actual movement trail", new Vector3[0], traceMaterial, .003f, false);
            activeBand = Line("Active free width", new Vector3[2], markerMaterial, .002f, false);
            var path = new Vector3[course.Faces.Count * 2];
            for (int i = 0; i < course.Faces.Count; i++)
            {
                var face = course.Faces[i];
                var bounds = face.HoldArea;
                Line("Face " + (i + 1), new[] {
                    new Vector3(bounds.xMin, bounds.yMin, face.Depth),
                    new Vector3(bounds.xMax, bounds.yMin, face.Depth),
                    new Vector3(bounds.xMax, bounds.yMax, face.Depth),
                    new Vector3(bounds.xMin, bounds.yMax, face.Depth)
                }, faceMaterial, .003f, true);
                path[i * 2] = new Vector3(face.PathStart.x, face.PathStart.y, PathDepth);
                path[i * 2 + 1] = new Vector3(face.PathEnd.x, face.PathEnd.y, PathDepth);
            }
            Line("Camera path", path, pathMaterial, .005f, false);
            var point = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            point.name = "Applied camera position";
            Destroy(point.GetComponent<Collider>());
            marker = point.transform;
            marker.SetParent(drawing.transform, false);
            marker.localScale = Vector3.one * .02f;
            var renderer = point.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = markerMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            drawing.SetActive(false);
        }

        LineRenderer Line(string label, Vector3[] points, Material material, float width, bool loop)
        {
            var node = new GameObject(label);
            node.transform.SetParent(drawing.transform, false);
            var line = node.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.positionCount = points.Length;
            line.SetPositions(points);
            line.widthMultiplier = width;
            line.loop = loop;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        void DrawCorridor(FloatingDemoCourse course)
        {
            var vertices = new List<Vector3>();
            var free = new List<int>();
            var edges = new List<int>();
            for (int f = 0; f < course.Faces.Count; f++)
            {
                float start = f == 0 ? course.Faces[f].PathStart.y : course.Faces[f - 1].PathEnd.y;
                float end = course.Faces[f].PathEnd.y;
                int steps = Mathf.Max(1, Mathf.CeilToInt((end - start) / .02f));
                var left = new Vector3[steps + 1];
                var right = new Vector3[steps + 1];
                for (int i = 0; i <= steps; i++)
                {
                    float y = Mathf.Lerp(start, end, (float)i / steps);
                    var band = run.CameraPath.Sample(f, y);
                    int index = vertices.Count;
                    left[i] = new Vector3(band.Center - band.HalfWidth, y, PathDepth);
                    right[i] = new Vector3(band.Center + band.HalfWidth, y, PathDepth);
                    vertices.Add(left[i]);
                    vertices.Add(new Vector3(band.Center - band.FreeHalfWidth, y, PathDepth));
                    vertices.Add(new Vector3(band.Center + band.FreeHalfWidth, y, PathDepth));
                    vertices.Add(right[i]);
                    if (i == 0) continue;
                    for (int strip = 0; strip < 3; strip++)
                    {
                        var triangles = strip == 1 ? free : edges;
                        int a = index - 4 + strip;
                        triangles.AddRange(new[] { a, a + 1, a + 4, a + 1, a + 5, a + 4 });
                    }
                }
                Line("Corridor left " + f, left, pathMaterial, .002f, false);
                Line("Corridor right " + f, right, pathMaterial, .002f, false);
            }
            corridorMesh = new Mesh { name = "Camera freedom and correction bands" };
            corridorMesh.SetVertices(vertices);
            corridorMesh.subMeshCount = 2;
            corridorMesh.SetTriangles(free, 0);
            corridorMesh.SetTriangles(edges, 1);
            corridorMesh.RecalculateBounds();
            var surface = new GameObject("Camera corridor");
            surface.transform.SetParent(drawing.transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = corridorMesh;
            var renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { freeMaterial, edgeMaterial };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        void LateUpdate()
        {
            if (drawing == null) return;
            drawing.SetActive(!run.IsPaused && !run.IsCompleted && run.Rope == null);
            var applied = run.MovingRoot.localPosition;
            marker.localPosition = new Vector3(origin.x - applied.x, origin.y - applied.y, PathDepth);
            if (run.Motor.Height == 0 && previousHeight > 0) history.Clear();
            previousHeight = run.Motor.Height;
            if (!drawing.activeSelf) return;
            var position = marker.localPosition;
            if (history.Count == 0 || Vector3.Distance(history[history.Count - 1], position) >= .01f)
            {
                if (history.Count == 2048) history.RemoveAt(0);
                history.Add(position);
                trail.positionCount = history.Count;
                trail.SetPositions(history.ToArray());
            }
            var band = run.CameraPath.Sample(run.CameraPath.ActiveFace, position.y);
            activeBand.SetPosition(0, new Vector3(band.Center - band.FreeHalfWidth, position.y, PathDepth));
            activeBand.SetPosition(1, new Vector3(band.Center + band.FreeHalfWidth, position.y, PathDepth));
        }

        void OnDestroy()
        {
            if (drawing != null) Destroy(drawing);
            Destroy(faceMaterial);
            Destroy(pathMaterial);
            Destroy(markerMaterial);
            Destroy(freeMaterial);
            Destroy(edgeMaterial);
            Destroy(traceMaterial);
            Destroy(corridorMesh);
        }
    }
}
#endif
