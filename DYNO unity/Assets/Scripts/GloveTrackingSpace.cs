using UnityEngine;
using Unity.XR.CoreUtils;

// The forest is loaded additively; hand joints are in the XR tracking space,
// not the authored forest/preview object's world position.
[DefaultExecutionOrder(-10000)]
public sealed class GloveTrackingSpace : MonoBehaviour
{
 Transform space;
 bool warned;
 float started;
 void OnEnable(){started=Time.unscaledTime;}
 void Update(){
  // The game presenter owns its own glove instance. This forest-scene copy is only a preview.
  if(FindFirstObjectByType<SuperVision.VirtualGloves.VirtualGlovePresenter>()){gameObject.SetActive(false);return;}
  if(!space){
   var origin=FindFirstObjectByType<XROrigin>();
   if(origin)space=origin.CameraFloorOffsetObject ? origin.CameraFloorOffsetObject.transform : origin.transform;
  }
  if(!space){
   if(!warned && Time.unscaledTime-started>5){Debug.LogWarning("Glove needs the main scene's XR Origin. Open the main ReachMeasurement scene for device testing.",this);warned=true;}
   return;
  }
  transform.SetPositionAndRotation(space.position,space.rotation);
  var parentScale=transform.parent?transform.parent.lossyScale:Vector3.one;
  var scale=space.lossyScale;
  transform.localScale=new Vector3(scale.x/parentScale.x,scale.y/parentScale.y,scale.z/parentScale.z);
 }
}
