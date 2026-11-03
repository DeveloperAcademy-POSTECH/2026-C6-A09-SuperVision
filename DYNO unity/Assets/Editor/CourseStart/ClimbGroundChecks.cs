using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using SuperVision.ExperimentalClimb;

public static class ClimbGroundChecks
{
    public static void Verify()
    {
        int maximum=0;
        foreach(int seed in new[]{20261031,1,2,3,4,5,6,7,8,9,10}) {
            var layout=new SeededClimbLayout(seed);var style=new CliffStyle();
            var cliff=NaturalCliffMesh.Build(layout,style,layout.Bounds.max.y+style.summitRise);
            var ground=ClimbGroundMesh.Build(seed,new ClimbGroundStyle(),cliff.BaseRim,cliff.Mesh.bounds.max.z);
            maximum=Math.Max(maximum,ground.TriangleCount);
            Check(ground.TriangleCount<2000,"Ground triangle budget");
            foreach(var mesh in new[]{ground.Terrain,ground.Foundation,ground.Stones}) {
                var v=mesh.vertices;
                for(int i=0;i<v.Length;i+=3) {
                    var cross=Vector3.Cross(v[i+1]-v[i],v[i+2]-v[i]);
                    Check(!float.IsNaN(cross.magnitude)&&!float.IsInfinity(cross.magnitude)&&cross.magnitude>1e-6f,"Finite nondegenerate ground triangles");
                    if(mesh==ground.Terrain)Check(cross.y>0,"Terrain faces the user above it");
                }
            }
            var rubble=ground.Stones.vertices;
            const int verticesPerRock=6*3*3;
            for(int rock=0;rock<rubble.Length;rock+=verticesPerRock) {
                var center=rubble[rock]; // Center of each top fan, in the same local frame.
                for(int i=rock;i<rock+verticesPerRock;i+=3) {
                    var normal=Vector3.Cross(rubble[i+1]-rubble[i],rubble[i+2]-rubble[i]);
                    if((i-rock)%9==0)Check(normal.y>0,"Rubble top faces upward");
                    else {
                        var radial=(rubble[i]+rubble[i+1]+rubble[i+2])/3-center;radial.y=0;
                        Check(Vector3.Dot(normal,radial)>0,"Rubble sides face outward instead of disappearing through back-face culling");
                    }
                }
            }
            var terrain=ground.Terrain.vertices;
            for(float x=-1;x<=1;x+=.25f)for(float z=-1;z<=1;z+=.25f) {
                float y=Height(terrain,x,z);
                Check(Mathf.Abs(y-ground.FloorY)<.0001f,"Two metre footprint stays level at the fixed initial height");
            }
            for(int angle=0;angle<360;angle+=5)foreach(float radius in new[]{2,8,15,22,32}) {
                float a=angle*Mathf.Deg2Rad;
                Check(!float.IsNaN(Height(terrain,Mathf.Cos(a)*radius,Mathf.Sin(a)*radius)),"Ground surrounds the starting point without holes");
            }
            // Each actual bottom cliff vertex must be overlapped by the foundation top,
            // and the skirt must continue below the highest terrain variation at the base.
            var skirt=ground.Foundation.vertices;
            foreach(var point in cliff.BaseRim) {
                bool joined=false;
                foreach(var vertex in skirt)if((vertex-(point+new Vector3(0,.02f,-.008f))).sqrMagnitude<1e-8f)joined=true;
                Check(joined,"Foundation joins every lower cliff vertex");
            }
            Check(ground.Foundation.bounds.min.y<ground.FloorY-.15f,"Foundation buried below terrain");
            Check(ground.Stones.bounds.max.y<layout[0].position.y-.15f,"Rubble remains below starting holds");
            if(seed==20261031) {
                string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.local-work"));
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir,"ground-terrain.json"),JsonUtility.ToJson(new NaturalCliffChecks.Snapshot{vertices=terrain,triangles=ground.Terrain.triangles}));
                File.WriteAllText(Path.Combine(dir,"ground-rocks.json"),JsonUtility.ToJson(new NaturalCliffChecks.Snapshot{vertices=ground.Foundation.vertices,triangles=ground.Foundation.triangles}));
            }
            foreach(var mesh in new[]{cliff.Mesh,ground.Terrain,ground.Foundation,ground.Stones})UnityEngine.Object.DestroyImmediate(mesh);
        }
        Debug.Log("CLIMB_GROUND_GEOMETRY_PASSED seeds=11 flat-footprint=891 radial-rays=3960 foundation/clearance maxTriangles="+maximum);
    }
    static float Height(Vector3[] vertices,float x,float z)
    {
        for(int i=0;i<vertices.Length;i+=3) {
            var a=vertices[i];var b=vertices[i+1];var c=vertices[i+2];
            float det=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
            if(Mathf.Abs(det)<1e-8f)continue;
            float u=((b.z-c.z)*(x-c.x)+(c.x-b.x)*(z-c.z))/det;
            float v=((c.z-a.z)*(x-c.x)+(a.x-c.x)*(z-c.z))/det;
            if(u>=-.00001f&&v>=-.00001f&&u+v<=1.00001f)return u*a.y+v*b.y+(1-u-v)*c.y;
        }
        return float.NaN;
    }
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    public static void Run(){try{Verify();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
