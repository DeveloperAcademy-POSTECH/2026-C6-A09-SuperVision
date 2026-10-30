#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
namespace SuperVision.CourseStart
{
    // Replaceable visual fixture. No measurement, route calculation or hand interaction.
    public sealed class PlaceholderCourseView : MonoBehaviour
    {
        public Material material;
        GameObject content;
        public bool IsPrepared => content != null;
        public void Prepare()
        {
            Clear();
            content = new GameObject("Development placeholder course");
            content.transform.SetParent(transform, false);
            Add(PrimitiveType.Cube, new Vector3(0, 0, 2), new Vector3(2, 2, .05f), Color.gray);
            for (int i = 0; i < 5; i++)
                Add(PrimitiveType.Sphere, new Vector3(-.6f + .3f * i, -.2f + .4f * (i % 2), 1.9f), Vector3.one * .1f, Color.blue);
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
            renderer.material.color = color;
        }
        public void Clear()
        {
            if (content == null) return;
            foreach (var renderer in content.GetComponentsInChildren<Renderer>()) Destroy(renderer.material);
            Destroy(content); content = null;
        }
        void OnDestroy() { Clear(); }
    }
}
#endif
