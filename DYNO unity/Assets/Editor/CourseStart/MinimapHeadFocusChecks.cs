#if UNITY_EDITOR
using System;
using UnityEngine;
using SuperVision.MountainMinimap;
public static class MinimapHeadFocusChecks {
 public static void Verify() {
  var focus=new MinimapHeadFocus();
  for(int i=0;i<2;i++)focus.Step(true,true,.1f);
  if(focus.Active)throw new Exception("Activated before dwell");
  focus.Step(true,true,.1f);focus.Step(true,true,.1f);
  if(!focus.Active || focus.Alpha<.99f)throw new Exception("Dwell did not reveal");
  for(int i=0;i<4;i++)focus.Step(true,false,.1f);
  if(!focus.Active)throw new Exception("Exited without grace");
  focus.Step(true,true,.1f);
  if(!focus.Active)throw new Exception("Reentry flickered");
  for(int i=0;i<7;i++)focus.Step(true,false,.1f);
  if(focus.Active || focus.Alpha>0)throw new Exception("Exit did not fade");
  for(int i=0;i<5;i++)focus.Step(true,true,.1f);
  focus.Step(false,true,.1f);
  if(focus.Active || focus.Alpha>0)throw new Exception("Tracking lost but label remains");
  var bounds=new Bounds(Vector3.zero,new Vector3(2,2,1));
  if(!MinimapHeadFocus.Contains(new Ray(new Vector3(.8f,.8f,3),Vector3.back),bounds))throw new Exception("Broad target rejected");
  if(MinimapHeadFocus.Contains(new Ray(new Vector3(0,0,3),Vector3.forward),bounds))throw new Exception("Behind head activated");
  if(MinimapHeadFocus.Contains(new Ray(new Vector3(4,0,3),Vector3.back),bounds))throw new Exception("Outside target activated");
  // The ray misses the visible box by roughly six degrees: entry should now be forgiving.
  var nearby=new Ray(new Vector3(0,0,3),Quaternion.Euler(0,28,0)*Vector3.back);
  if(MinimapHeadFocus.Contains(nearby,bounds) || !MinimapHeadFocus.Contains(nearby,bounds,8))throw new Exception("Near-edge entry margin missing");
  var farther=new Ray(new Vector3(0,0,3),Quaternion.Euler(0,33,0)*Vector3.back);
  if(MinimapHeadFocus.Contains(farther,bounds,8) || !MinimapHeadFocus.Contains(farther,bounds,12))throw new Exception("Entry/exit hysteresis margin missing");
  if(MinimapHeadFocus.Contains(new Ray(new Vector3(0,0,3),Vector3.forward),bounds,12))throw new Exception("Forgiving margin accepted behind head");
  Debug.Log("HEAD_FOCUS_CHECKS_PASSED dwell/grace/reentry/fade/tracking loss/broad target/behind/outside");
 }
}
#endif
