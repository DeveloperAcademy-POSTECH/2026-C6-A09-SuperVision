#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.CourseStart
{
    // Visual footing only. Never participates in contacts, locomotion or measurement.
    public sealed class UserFootplate : MonoBehaviour
    {
        public void Initialize(Transform courseRoot,Vector3 headAtEntry,float floorY,Quaternion forward,float width,float surfaceOffset){
            transform.SetParent(courseRoot,false);
            transform.SetPositionAndRotation(new Vector3(headAtEntry.x,floorY+surfaceOffset,headAtEntry.z),forward);
            transform.localScale=Vector3.one*Mathf.Clamp(width,.5f,3f);
            SetVisible(false);
        }
        public void SetVisible(bool visible){gameObject.SetActive(visible);}
    }
}
#endif
