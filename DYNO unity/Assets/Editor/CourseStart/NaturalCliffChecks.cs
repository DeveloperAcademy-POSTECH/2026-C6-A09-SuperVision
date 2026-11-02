using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class NaturalCliffChecks
{
    [Serializable] public class Snapshot { public Vector3[] vertices,holds; public int[] triangles; }
    static void CheckTopology(Mesh mesh)
    {
        var v=mesh.vertices;
        var edges=new System.Collections.Generic.Dictionary<(Vector3,Vector3),int>();
        void Edge(Vector3 a,Vector3 b) {
            int cmp=a.x.CompareTo(b.x);if(cmp==0)cmp=a.y.CompareTo(b.y);if(cmp==0)cmp=a.z.CompareTo(b.z);
            var key=cmp<0?(a,b):(b,a);edges.TryGetValue(key,out int count);edges[key]=count+1;
        }
        for(int i=0;i<v.Length;i+=3) {
            float area=Vector3.Cross(v[i+1]-v[i],v[i+2]-v[i]).magnitude;
            if(float.IsNaN(area)||float.IsInfinity(area)||area<=.000001f)throw new Exception("Degenerate rock triangle "+i/3);
            Edge(v[i],v[i+1]);Edge(v[i+1],v[i+2]);Edge(v[i+2],v[i]);
        }
        foreach(var edge in edges)if(edge.Value!=2)throw new Exception("Open or nonmanifold rock edge "+edge.Key+" count="+edge.Value);
        if(v.Length/3>6000)throw new Exception("Rock exceeds 6000-triangle budget");
    }
    public static void Run()
    {
        try {
            int maximum=0;
            foreach(int seed in new[]{20261031,1,2,3,4,5,6,7,8,9,10}) {
                var layout=new SeededClimbLayout(seed);var style=new CliffStyle();
                var result=NaturalCliffMesh.Build(layout,style,layout.Bounds.max.y+style.summitRise);
                var mesh=result.Mesh;var v=mesh.vertices;maximum=Math.Max(maximum,v.Length/3);
                if(seed==20261031) {
                    var initialHolds=new Vector3[layout.Count];for(int h=0;h<layout.Count;h++)initialHolds[h]=layout[h].position;
                    string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.local-work"));Directory.CreateDirectory(folder);
                    File.WriteAllText(Path.Combine(folder,"block-debug.json"),JsonUtility.ToJson(new Snapshot{vertices=v,triangles=mesh.triangles,holds=initialHolds}));
                }
                try {CheckTopology(mesh);}catch(Exception e) {
                    string dump=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.local-work/block-failed.json"));
                    File.WriteAllText(dump,JsonUtility.ToJson(new Snapshot{vertices=v,triangles=mesh.triangles}));
                    throw new Exception("seed="+seed+" "+e.Message);
                }
                if(mesh.bounds.size.x<4)throw new Exception("Shoulders did not expand");
                if(Mathf.Abs(mesh.bounds.max.z-(layout.Bounds.max.z+style.summitDepth))>.0001f)throw new Exception("Minimap depth changed seed="+seed+" actual="+mesh.bounds.max.z+" expected="+(layout.Bounds.max.z+style.summitDepth));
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
                        if(z<p.z-.0002f)throw new Exception("Geometry occludes mount footprint seed="+seed+" hold="+h+" delta="+(z-p.z)+" point="+p.ToString("F5")+" triangle="+i/3);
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
            // Same layout and shader-independent geometry for the two visual candidates.
            foreach(float relief in new[]{.22f,.35f}) {
                var layout=new SeededClimbLayout(20261031);var style=new CliffStyle{mountainRelief=relief};
                var mesh=NaturalCliffMesh.Build(layout,style,layout.Bounds.max.y+style.summitRise).Mesh;
                CheckTopology(mesh);
                var holds=new Vector3[layout.Count];for(int h=0;h<holds.Length;h++)holds[h]=layout[h].position;
                string name=relief<.3f?"block-weak.json":"block-strong.json";
                File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath,"../../.local-work/"+name)),JsonUtility.ToJson(new Snapshot{vertices=mesh.vertices,triangles=mesh.triangles,holds=holds}));
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            Debug.Log("NATURAL_CLIFF_PASSED seeds=11 footprint=3168 normals/occlusion/depth/width maxTriangles="+maximum);
            EditorApplication.Exit(0);
        }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
