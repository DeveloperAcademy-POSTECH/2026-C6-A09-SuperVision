#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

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
        Material faceMaterial, pathMaterial, markerMaterial;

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

        void Line(string label, Vector3[] points, Material material, float width, bool loop)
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
        }

        void LateUpdate()
        {
            if (drawing == null) return;
            drawing.SetActive(!run.IsPaused && !run.IsCompleted && run.Rope == null);
            var applied = run.MovingRoot.localPosition;
            marker.localPosition = new Vector3(origin.x - applied.x, origin.y - applied.y, PathDepth);
        }

        void OnDestroy()
        {
            if (drawing != null) Destroy(drawing);
            Destroy(faceMaterial);
            Destroy(pathMaterial);
            Destroy(markerMaterial);
        }
    }
}
#endif
