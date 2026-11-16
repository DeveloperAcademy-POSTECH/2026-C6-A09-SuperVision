#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Decorative flag and companions placed relative to the supplied course surface.
    public static class SummitFlagMarker
    {
        // Old arrow top +.055m minus post bottom -.82m = .875m.
        public const float Height = .875f;
        // The authored final plateau extends to the right of its landing point.
        public static readonly Vector3 FinalOffsetFromLanding=new Vector3(.20f,0,.25f);
        // Display fixture origin; the live final island supplies its landing point.
        public static readonly Vector3 BaseInCourse = new Vector3(.04f,-1.15f,.68f);
        public static GameObject PlaceOnFinalSummit(Transform scenery,Vector3 landing)
        {
            var marker=Place(scenery,scenery,landing+FinalOffsetFromLanding);
            // The final landing shelf is narrower than the tutorial's resting area.
            // Reduce spacing, keeping the chosen character sizes and idle rigs intact.
            foreach(Transform companion in marker.transform.GetChild(1))
            {
                var point=companion.localPosition;point.x*=.65f;companion.localPosition=point;
            }
            var placement=Resources.Load<SummitDecorationPlacementSettings>("SummitDecorationPlacement");
            if(placement!=null)SummitDecorationPlacementSettings.Apply(marker.transform,landing,placement.poses);
            FaceCharactersTowardLanding(marker.transform,landing);
            return marker;
        }
        public static void FaceCharactersTowardLanding(Transform marker,Vector3 landing)
        {
            var characters=marker.Find("SummitCharacters");
            if(characters==null)return;
            var frame=marker.parent;
            var target=frame!=null?frame.TransformPoint(landing):landing;
            var up=frame!=null?frame.up:Vector3.up;
            foreach(Transform companion in characters)
            {
                // The model's eyes face +Z. Use the final position after all saved
                // group/individual transforms, rather than the old flag-local origin.
                var toward=Vector3.ProjectOnPlane(target-companion.position,up);
                if(toward.sqrMagnitude>.000001f)
                    companion.rotation=Quaternion.LookRotation(toward,up);
            }
        }
        public static GameObject Place(Transform scenery,Transform courseFrame)
            => Place(scenery,courseFrame,BaseInCourse);
        public static GameObject Place(Transform scenery,Transform courseFrame,Vector3 baseInCourse)
        {
            var prefab=Resources.Load<GameObject>("SummitFlag");
            if(prefab==null)throw new System.InvalidOperationException("SummitFlag prefab missing; bake the supplied summit flag before building.");
            var characters=Resources.Load<GameObject>("SummitCharacters");
            if(characters==null)throw new System.InvalidOperationException("SummitCharacters prefab missing; bake the supplied summit characters before building.");
            var marker=new GameObject("Summit flag and characters");
            marker.transform.SetParent(scenery,false);
            marker.transform.SetPositionAndRotation(courseFrame.TransformPoint(baseInCourse),courseFrame.rotation);
            var flag=Object.Instantiate(prefab,marker.transform,false);flag.name="Summit flag";
            flag.transform.localScale=Vector3.one*Height;
            Object.Instantiate(characters,marker.transform,false).name="SummitCharacters";
            return marker;
        }
    }
}
#endif
