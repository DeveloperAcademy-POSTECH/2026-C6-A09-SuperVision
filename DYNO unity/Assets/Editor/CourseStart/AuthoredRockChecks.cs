using System;
using SuperVision.Climbing;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;

// Run with FloatingDemoChecks through the normal course entry and hand replay.
public static class AuthoredRockChecks
{
    public static void Verify(PlaceholderCourseView view)
    {
        var v=view;var wall=v.Backdrop;
        if(wall==null || !wall.IsBuilt)throw new Exception("Tutorial was not built");
        var run=v.ClimbRun;
        if(run.Count!=13 || !wall.SurfaceMesh.name.StartsWith("Tutorial("))
            throw new Exception("Expected authored tutorial");
        var probe=new GameObject("isolated mesh probe").AddComponent<MeshCollider>();
        probe.sharedMesh=wall.SurfaceMesh;
        float maxError=0;
        void CheckMount(OrientedHoldContact hold)
        {
            int index=run.Holds.IndexOf(hold.GetComponent<ClimbingHold>());
            float overlap=index>=0 ? run.MountOverlapFor(index) : v.cliffStyle.mountOverlap;
            var b=hold.LocalBounds;
            for(int i=0;i<4;i++){
                var back=new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,b.max.z);
                var p=wall.transform.InverseTransformPoint(hold.transform.TransformPoint(back));
                var r=new Ray(p-Vector3.forward,Vector3.forward);
                if(!probe.Raycast(r,out var hit,2))throw new Exception("Unsupported hold at "+p);
                float err=index>=0 && run.Holds[index].UsesAuthoredVariant
                    ? Mathf.Max(0,p.z-hit.point.z-overlap)
                    : Mathf.Abs(p.z-hit.point.z-overlap);
                if(err>.001f)throw new Exception("Seat error "+err+" at "+p);
                maxError=Mathf.Max(err,maxError);
            }
        }
        foreach(var hold in run.Holds)CheckMount(hold.GetComponent<OrientedHoldContact>());
        CheckMount(wall.TutorialHold.GetComponent<OrientedHoldContact>());
        CheckMount(wall.SummitHold.GetComponent<OrientedHoldContact>());
        if(!probe.Raycast(new Ray(wall.SummitLanding+Vector3.up,Vector3.down),out var top,2)
            || Vector3.Distance(top.point,wall.SummitLanding)>.001f || top.normal.y<.999f)
            throw new Exception("Unsupported landing");
        UnityEngine.Object.DestroyImmediate(probe.gameObject);
        Debug.Log($"TUTORIAL_ROCK_FIT_PASS 13 route + 2 wide grips, 60 corners, max seat error {maxError*1000:F3} mm; flat landing {top.point}");

        var mesh = wall.SurfaceMesh;
        if (mesh.uv.Length != mesh.vertexCount || mesh.normals.Length != mesh.vertexCount)
        throw new Exception("Tutorial UVs or authored normals missing");
        var tutorialMaterial = wall.GetComponent<MeshRenderer>().sharedMaterial;
        if (tutorialMaterial.GetFloat("_UseRockUV") != 2 ||
        tutorialMaterial.GetTexture("_BaseMap") != Resources.Load<Texture2D>("FloatingRocks/TutorialStone"))
        throw new Exception("Tutorial clean-region projection missing");
        var lower = run.GetComponent<DemoRopeTraverse>().MainRun;
        var upper = lower.GetComponent<DemoRopeTraverse>();
        foreach (var course in new[] { lower, upper.MainRun, upper.StoneRun })
        {
        var renderer = course.MovingRoot.GetComponent<MeshRenderer>();
        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        if (renderer.sharedMaterial.GetFloat("_UseRockUV") != 0 ||
            block.GetTexture("_BaseMap") != Resources.Load<Texture2D>("FloatingRocks/Stone"))
            throw new Exception("Main course must project stone in rock coordinates: " + course.name);
        }
        Debug.Log("AUTHORED_ROCK_MATERIALS_PASS tutorial atlas + lower/upper/approach projection");
    }
}
