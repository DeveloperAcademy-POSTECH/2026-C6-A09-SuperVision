using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class NaturalCliffChecks
{
    [Serializable] public class Snapshot { public Vector3[] vertices,holds; public int[] triangles; }
    public static void Run()
    {
        try {
            int maximum=0;
            foreach(int seed in new[]{20261031,1,2,3,4,5,6,7,8,9,10}) {
                var layout=new SeededClimbLayout(seed);var style=new CliffStyle();
                var result=NaturalCliffMesh.Build(layout,style,layout.Bounds.max.y+style.summitRise);
                var mesh=result.Mesh;var v=mesh.vertices;maximum=Math.Max(maximum,v.Length/3);
                if(mesh.bounds.size.x<4)throw new Exception("Shoulders did not expand");
                if(Mathf.Abs(mesh.bounds.max.z-(layout.Bounds.max.z+style.summitDepth))>.0001f)throw new Exception("Minimap depth changed");
                for(int h=0;h<layout.Count;h++)foreach(float dx in new[]{-.06f,0,.06f})foreach(float dy in new[]{-.045f,0,.045f}) {
                    var p=layout[h].position+new Vector3(dx,dy,0);p.z=layout.FacetFor(h).Depth(p.x,p.y);
                    bool hit=false;
                    for(int i=0;i<v.Length;i+=3) {
                        var a=v[i];var b=v[i+1];var c=v[i+2];
                        if(p.x<Mathf.Min(a.x,Mathf.Min(b.x,c.x))||p.x>Mathf.Max(a.x,Mathf.Max(b.x,c.x))||p.y<Mathf.Min(a.y,Mathf.Min(b.y,c.y))||p.y>Mathf.Max(a.y,Mathf.Max(b.y,c.y)))continue;
                        float det=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y);if(Mathf.Abs(det)<1e-8f)continue;
                        float u=((b.y-c.y)*(p.x-c.x)+(c.x-b.x)*(p.y-c.y))/det;
                        float w=((c.y-a.y)*(p.x-c.x)+(a.x-c.x)*(p.y-c.y))/det;float q=1-u-w;
                        if(u<-.0001f||w<-.0001f||q<-.0001f)continue;
                        float z=u*a.z+w*b.z+q*c.z;
                        if(z<p.z-.0002f)throw new Exception("Geometry occludes mount footprint seed="+seed+" hold="+h);
                        if(Mathf.Abs(z-p.z)<.0002f && Vector3.Dot(Vector3.Cross(b-a,c-a).normalized,-layout.FacetFor(h).Inward)>.999f)hit=true;
                    }
                    if(!hit)throw new Exception("Mount footprint/normal mismatch seed="+seed+" hold="+h);
                }
                if(seed==20261031) {
                    var holds=new Vector3[layout.Count];for(int h=0;h<holds.Length;h++)holds[h]=layout[h].position;
                    string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.local-work"));Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir,"natural-mesh.json"),JsonUtility.ToJson(new Snapshot{vertices=v,triangles=mesh.triangles,holds=holds}));
                }
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            Debug.Log("NATURAL_CLIFF_PASSED seeds=11 footprint=3168 normals/occlusion/depth/width maxTriangles="+maximum);
            EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
