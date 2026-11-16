#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Decorative companions on the landing surface; no collider or progression input.
    public static class CheckpointCharacterMarker
    {
        public const float Height=.25f;
        public static readonly Vector3 OffsetFromLanding=new Vector3(-.54f,0,1.88f);
        // The lower island ends about 1.05m beyond its landing here. Leave room
        // for the animated feet while moving Cha12 toward that far edge.
        public static readonly Vector3 SecondOffsetFromLanding=new Vector3(-2.2f,0,.30f);
        public static Vector3 GetSavedOffset(bool secondCheckpoint)
        {
            var settings=Resources.Load<CheckpointCharacterPlacementSettings>("CheckpointCharacterPlacement");
            return settings!=null?(secondCheckpoint?settings.secondOffset:settings.firstOffset)
                :(secondCheckpoint?SecondOffsetFromLanding:OffsetFromLanding);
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
            marker.transform.localRotation=Quaternion.LookRotation(new Vector3(-offset.x,0,-offset.z),Vector3.up);
            marker.transform.localScale=Vector3.one*Height;
            return marker;
        }
    }
}
#endif
