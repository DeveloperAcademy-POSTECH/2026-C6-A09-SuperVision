#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEditor;

public static class ReachPlaneSnapshotChecks {
    public static void Run() {
        try {
            var tracking=Matrix4x4.TRS(new Vector3(3,1,-2),Quaternion.Euler(0,37,0),Vector3.one);
            var anchor=Matrix4x4.TRS(new Vector3(.3f,.8f,-1),Quaternion.Euler(15,40,0),Vector3.one);
            var extent=Matrix4x4.TRS(new Vector3(.2f,0,.4f),Quaternion.Euler(0,28,0),Vector3.one);
            var snapshot=anchor*extent;var values=new float[16];
            for(int c=0;c<4;c++) for(int r=0;r<4;r++) values[c*4+r]=snapshot[r,c];
            var world=ReachUnityPlatformBridge.PlaneSnapshotToWorld(tracking,values);
            foreach(var point in new[]{Vector3.zero,new Vector3(.5f,0,.7f),new Vector3(-.5f,0,-.7f)}) {
                var canonicalPoint=new Vector3(point.x,point.y,-point.z);
                var native=anchor.MultiplyPoint3x4(extent.MultiplyPoint3x4(canonicalPoint));
                var expected=tracking.MultiplyPoint3x4(new Vector3(native.x,native.y,-native.z));
                if(Vector3.Distance(world.MultiplyPoint3x4(point),expected)>.00001f) throw new Exception("Rotated/offset extent or tracking frame lost");
            }
            bool rejected=false;
            try { ReachUnityPlatformBridge.PlaneSnapshotToWorld(tracking,new float[15]); }
            catch(ArgumentException) { rejected=true; }
            if(!rejected)throw new Exception("Malformed snapshot accepted");
            Debug.Log("REACH_PLANE_SNAPSHOT_CHECKS_PASSED rotated extent / tracking frame / handedness / invalid buffer");
            EditorApplication.Exit(0);
        } catch(Exception error) { Debug.LogException(error);EditorApplication.Exit(1); }
    }
}
#endif
