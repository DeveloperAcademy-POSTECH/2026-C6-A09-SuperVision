#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Decorative flag and characters at the original post location. No gameplay input.
    public static class SummitFlagMarker
    {
        // Old arrow top +.055m minus post bottom -.82m = .875m.
        public const float Height = .875f;
        public static readonly Vector3 BaseInCourse = new Vector3(.04f,-1.15f,.68f);
        public static GameObject Place(Transform scenery,Transform courseFrame)
        {
            var prefab=Resources.Load<GameObject>("SummitFlag");
            if(prefab==null)throw new System.InvalidOperationException("SummitFlag prefab missing; bake the supplied summit flag before building.");
            var characters=Resources.Load<GameObject>("SummitCharacters");
            if(characters==null)throw new System.InvalidOperationException("SummitCharacters prefab missing; bake the supplied summit characters before building.");
            var marker=new GameObject("Summit flag and characters");
            marker.transform.SetParent(scenery,false);
            marker.transform.SetPositionAndRotation(courseFrame.TransformPoint(BaseInCourse),courseFrame.rotation);
            var flag=Object.Instantiate(prefab,marker.transform,false);flag.name="Summit flag";
            flag.transform.localScale=Vector3.one*Height;
            Object.Instantiate(characters,marker.transform,false);
            return marker;
        }
    }
}
#endif
