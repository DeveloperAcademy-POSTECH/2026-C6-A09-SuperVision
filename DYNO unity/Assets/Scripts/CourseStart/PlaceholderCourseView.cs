#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using System.Collections.Generic;
namespace SuperVision.CourseStart
{
    // Replaceable visual fixture. No measurement, route calculation or hand interaction.
    public sealed class PlaceholderCourseView : MonoBehaviour
    {
        public Material material;
        GameObject content;
        readonly List<(Material material, Color color)> colors = new List<(Material, Color)>();
        Camera camera;
        CameraClearFlags previousFlags;
        Color previousBackground;
        public float RevealProgress { get; private set; }
        public bool IsPrepared => content != null;
        public void Prepare()
        {
            Clear();
            camera = Camera.main;
            if (camera != null) {
                previousFlags = camera.clearFlags; previousBackground = camera.backgroundColor;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            }
            content = new GameObject("Development placeholder course");
            content.transform.SetParent(transform, false);
            Add(PrimitiveType.Cube, new Vector3(0, 0, 2), new Vector3(2, 2, .05f), Color.gray);
            for (int i = 0; i < 5; i++)
                Add(PrimitiveType.Sphere, new Vector3(-.6f + .3f * i, -.2f + .4f * (i % 2), 1.9f), Vector3.one * .1f, Color.blue);
            SetReveal(0);
            if (Camera.main != null)
            {
                var head = Camera.main.transform;
                var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (forward.sqrMagnitude > .01f) content.transform.SetPositionAndRotation(head.position, Quaternion.LookRotation(forward));
            }
        }
        void Add(PrimitiveType type, Vector3 position, Vector3 scale, Color color)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.transform.SetParent(content.transform, false);
            obj.transform.localPosition = position; obj.transform.localScale = scale;
            var renderer = obj.GetComponent<Renderer>();
            if (material != null) renderer.material = material;
            colors.Add((renderer.material, color));
            renderer.material.color = Color.black;
        }
        // Fade the game from black after the system has opened the full space.
        public void SetReveal(float value)
        {
            RevealProgress = Mathf.Clamp01(value);
            foreach (var item in colors) if (item.material != null) item.material.color = Color.Lerp(Color.black, item.color, RevealProgress);
        }
        public void Clear()
        {
            if (content == null) return;
            if (camera != null) { camera.clearFlags = previousFlags; camera.backgroundColor = previousBackground; camera = null; }
            foreach (var item in colors) if (item.material != null) Destroy(item.material);
            colors.Clear(); RevealProgress = 0;
            Destroy(content); content = null;
        }
        void OnDestroy() { Clear(); }
    }
}
#endif
