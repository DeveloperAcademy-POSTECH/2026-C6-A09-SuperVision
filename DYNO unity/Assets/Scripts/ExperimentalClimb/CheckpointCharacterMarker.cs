#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Decorative companions on the landing surface; no collider or progression input.
    public static class CheckpointCharacterMarker
    {
        public const float Height=.25f;
        public static readonly Vector3 OffsetFromLanding=new Vector3(-.42f,0,.55f);
        public static GameObject Place(Transform scenery,Vector3 landing,bool secondCheckpoint)
        {
            string resource=secondCheckpoint?"Purple_Crimp":"Blue_Facet";
            var prefab=Resources.Load<GameObject>("CheckpointCharacters/"+resource);
            if(prefab==null)throw new InvalidOperationException("Checkpoint character missing: "+resource+"; bake checkpoint characters before building.");
            var marker=UnityEngine.Object.Instantiate(prefab,scenery,false);
            marker.name=secondCheckpoint?"Checkpoint 2 character - Cha12":"Checkpoint 1 character - Cha07";
            marker.transform.localPosition=landing+OffsetFromLanding;
            marker.transform.localRotation=Quaternion.LookRotation(new Vector3(-OffsetFromLanding.x,0,-OffsetFromLanding.z),Vector3.up);
            marker.transform.localScale=Vector3.one*Height;
            return marker;
        }
    }
}
#endif
