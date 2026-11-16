#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Decorative replacement for the original carved arrow and post. No gameplay input.
    public static class SummitFlagMarker
    {
        // Old arrow top +.055m minus post bottom -.82m = .875m.
        public const float Height = .875f;
        public static readonly Vector3 BaseInCourse = new Vector3(.04f,-1.15f,.68f);
        public static GameObject Place(Transform scenery,Transform courseFrame)
        {
            var prefab=Resources.Load<GameObject>("SummitFlag");
            if(prefab==null)throw new System.InvalidOperationException("SummitFlag prefab missing; bake the supplied summit flag before building.");
            var marker=Object.Instantiate(prefab,scenery,false);
            marker.name="Summit flag marker";
            marker.transform.SetPositionAndRotation(courseFrame.TransformPoint(BaseInCourse),courseFrame.rotation);
            marker.transform.localScale=Vector3.one*Height;
            return marker;
        }
    }
}
#endif
