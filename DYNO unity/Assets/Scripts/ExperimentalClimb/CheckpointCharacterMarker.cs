#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Decorative companions on the landing surface; no collider or progression input.
    public static class CheckpointCharacterMarker
    {
        public const float Height=.25f;
        // Back-right of the landing; lower onto the shaped shoulder inside the rear edge.
        public static readonly Vector3 OffsetFromLanding=new Vector3(.50f,-.142f,1.25f);
        // The lower island ends about 1.05m beyond its landing here. Leave room
        // for the animated feet while moving Cha12 toward that far edge.
        public static readonly Vector3 SecondOffsetFromLanding=new Vector3(-1.873f,0,.358f);
        public static Vector3 GetSavedOffset(bool secondCheckpoint)
        {
            var settings=Resources.Load<CheckpointCharacterPlacementSettings>("CheckpointCharacterPlacement");
            return settings!=null?(secondCheckpoint?settings.secondOffset:settings.firstOffset)
                :(secondCheckpoint?SecondOffsetFromLanding:OffsetFromLanding);
        }
        public static float GetSavedYawOffset(bool secondCheckpoint)
        {
            if(!secondCheckpoint)return 0;
            var settings=Resources.Load<CheckpointCharacterPlacementSettings>("CheckpointCharacterPlacement");
            return settings!=null?settings.secondYawOffsetDegrees:30f;
        }
        public static Quaternion RotationFor(bool secondCheckpoint,Vector3 offset)
        {
            var towardLanding=new Vector3(-offset.x,0,-offset.z);
            if(towardLanding.sqrMagnitude<.00001f)towardLanding=Vector3.back;
            // Positive Y turns clockwise when viewed from above. Keep the authored
            // correction on the parent so the original child animation stays intact.
            return Quaternion.LookRotation(towardLanding,Vector3.up)*Quaternion.Euler(0,GetSavedYawOffset(secondCheckpoint),0);
        }
        public static GameObject Place(Transform scenery,Vector3 landing,bool secondCheckpoint)
        {
            string resource=secondCheckpoint?"Purple_Crimp":"Blue_Facet";
            var prefab=Resources.Load<GameObject>("CheckpointCharacters/"+resource);
            if(prefab==null)throw new InvalidOperationException("Checkpoint character missing: "+resource+"; bake checkpoint characters before building.");
            var marker=UnityEngine.Object.Instantiate(prefab,scenery,false);
            marker.name=secondCheckpoint?"Checkpoint 2 character - Cha12":"Checkpoint 1 character - Cha07";
            var offset=GetSavedOffset(secondCheckpoint);
            marker.transform.localPosition=landing+offset;
            marker.transform.localRotation=RotationFor(secondCheckpoint,offset);
            marker.transform.localScale=Vector3.one*Height;
            return marker;
        }
    }
}
#endif
