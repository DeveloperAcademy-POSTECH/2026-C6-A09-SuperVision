#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    [Serializable]
    public sealed class ClimbGroundStyle
    {
        [Tooltip("Fixed initial-eye offset, not a measured physical floor.")]
        [Range(.8f, 1.4f)] public float eyeClearance = 1.1f;
        [Range(15, 25)] public float radius = 22;
    }

    // All vertices use the same fixed course frame as the cliff. No camera following.
    public static class ClimbGroundMesh
    {
        public sealed class Result
        {
            public Mesh Terrain, Foundation, Stones;
            public float FloorY;
            public int TriangleCount => (Terrain.vertexCount + Foundation.vertexCount + Stones.vertexCount) / 3;
        }
        sealed class Builder
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                if (Vector3.Cross(b-a,c-a).sqrMagnitude < 1e-12f) return;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(color); colors.Add(color); colors.Add(color);
            }
            public void Up(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                if (Vector3.Cross(b-a,c-a).y < 0) Tri(a,c,b,color); else Tri(a,b,c,color);
            }
            public Mesh Finish(string name)
            {
                var mesh = new Mesh {name=name}; mesh.SetVertices(vertices); mesh.SetColors(colors);
                var indices = new int[vertices.Count]; for(int i=0;i<indices.Length;i++) indices[i]=i;
                mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
            }
        }
        public static Result Build(int seed, ClimbGroundStyle style, Vector3[] baseRim, float rearDepth)
        {
            if (baseRim == null || baseRim.Length < 2) throw new ArgumentException("Cliff lower rim required");
            float floor=-Mathf.Clamp(style.eyeClearance,.8f,1.4f), radius=Mathf.Clamp(style.radius,15,25);
            var terrain=new Builder(); var foundation=new Builder(); var stones=new Builder();
            var rng=new System.Random(seed ^ 0x4a39);
            const int segments=48;
            // The inner ring keeps the immediate floor flat. Sparse distant rings continue
            // behind the mountain curtains instead of exposing the edge of a floating disk.
            float[] radii={1.5f,2.8f,4.8f,8,14,radius,34,53,74};
            var rings=new Vector3[radii.Length,segments];
            for(int row=0;row<radii.Length;row++) for(int col=0;col<segments;col++) {
                float angle=col*Mathf.PI*2/segments;
                float jitter=row<2?0:((float)rng.NextDouble()-.5f)*.06f;
                float r=radii[row]*(1+jitter);
                float x=Mathf.Cos(angle)*r,z=Mathf.Sin(angle)*r;
                float y=floor;
                if(row>0 && row<7) {
                    float amplitude=Mathf.Lerp(.08f,.45f,Mathf.Clamp01((r-2)/20));
                    y+=((float)rng.NextDouble()-.5f)*amplitude;
                }
                if(row==7)y=floor-10-((float)rng.NextDouble()*2);
                if(row==8)y=floor-40;
                rings[row,col]=new Vector3(x,y,z);
            }
            Color Tint() {float value=.92f+(float)rng.NextDouble()*.12f;return new Color(value,value,value,1);}
            for(int col=0;col<segments;col++) {
                // Preserve the seeded outer terrain/rubble sequence while the flat center stays white.
                rng.NextDouble();
                terrain.Up(new Vector3(0,floor,0),rings[0,col],rings[0,(col+1)%segments],Color.white);
            }
            for(int row=0;row<radii.Length-1;row++) for(int col=0;col<segments;col++) {
                int next=(col+1)%segments;
                var a=rings[row,col];var b=rings[row,next];var c=rings[row+1,next];var d=rings[row+1,col];
                var tint=Color.Lerp(Color.white,Tint(),Mathf.Clamp01(row*.4f));
                if((row+col)%2==0){terrain.Up(a,b,c,tint);terrain.Up(a,c,d,tint);}
                else {terrain.Up(a,b,d,tint);terrain.Up(b,c,d,tint);}
            }
            // A skirt follows every actual lower cliff edge (including fractured depth),
            // overlaps the rock by 2 cm and terminates below the ground. It does not move holds.
            for(int i=0;i<baseRim.Length-1;i++) {
                var a=baseRim[i]+new Vector3(0,.02f,-.008f);
                var b=baseRim[i+1]+new Vector3(0,.02f,-.008f);
                var c=new Vector3(b.x*1.03f,floor-.18f,b.z-.18f);
                var d=new Vector3(a.x*1.03f,floor-.18f,a.z-.18f);
                foundation.Tri(a,b,c,Color.white);foundation.Tri(a,c,d,Color.white);
                var ar=new Vector3(a.x,a.y,rearDepth);var br=new Vector3(b.x,b.y,rearDepth);
                var cr=new Vector3(c.x,c.y,rearDepth+.05f);var dr=new Vector3(d.x,d.y,rearDepth+.05f);
                foundation.Tri(br,ar,dr,Color.white);foundation.Tri(br,dr,cr,Color.white);
                if(i==0){foundation.Tri(ar,a,d,Color.white);foundation.Tri(ar,d,dr,Color.white);}
                if(i==baseRim.Length-2){foundation.Tri(b,br,cr,Color.white);foundation.Tri(b,cr,c,Color.white);}
            }
            // Sparse angular rubble, kept away from the player's flat footprint and first holds.
            for(int rock=0;rock<18;rock++) {
                float side=rock%2==0?-1:1;
                float x=side*(1.65f+(float)rng.NextDouble()*4.2f);
                float z=-.6f+(float)rng.NextDouble()*3.2f;
                float width=.12f+(float)rng.NextDouble()*.3f,height=width*(.4f+(float)rng.NextDouble()*.5f);
                float y=TerrainHeight(x,z);
                var center=new Vector3(x,y-.03f,z);var ring=new Vector3[6];var top=new Vector3[6];
                for(int k=0;k<6;k++) {
                    float angle=k*Mathf.PI/3+rock*.71f;
                    float r=width*(.7f+(float)rng.NextDouble()*.5f);
                    ring[k]=center+new Vector3(Mathf.Cos(angle)*r,-.05f,Mathf.Sin(angle)*r*.7f);
                    top[k]=center+new Vector3(Mathf.Cos(angle)*r*.65f,height*(.7f+(float)rng.NextDouble()*.3f),Mathf.Sin(angle)*r*.45f);
                }
                for(int k=0;k<6;k++) {
                    int next=(k+1)%6;
                    stones.Up(center+Vector3.up*height,top[k],top[next],Color.white);
                    stones.Tri(ring[k],top[next],ring[next],Color.white);stones.Tri(ring[k],top[k],top[next],Color.white);
                }
            }
            return new Result {
                Terrain=terrain.Finish("Cliff foot terrain"),
                Foundation=foundation.Finish("Cliff lower connection"),
                Stones=stones.Finish("Sparse broken rubble"),
                FloorY=floor
            };

            float TerrainHeight(float x,float z)
            {
                // Rubble sits on the actual piecewise-planar surface, not a separate height function.
                var p=new Vector2(x,z);
                for(int row=0;row<radii.Length-1;row++)for(int col=0;col<segments;col++) {
                    int next=(col+1)%segments;var a=rings[row,col];var b=rings[row,next];var c=rings[row+1,next];var d=rings[row+1,col];
                    float? hit;
                    if((row+col)%2==0)hit=Height(a,b,c,p)??Height(a,c,d,p);
                    else hit=Height(a,b,d,p)??Height(b,c,d,p);
                    if(hit.HasValue)return hit.Value;
                }
                return floor;
            }
        }
        static float? Height(Vector3 a,Vector3 b,Vector3 c,Vector2 p)
        {
            float det=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
            if(Mathf.Abs(det)<1e-8f)return null;
            float u=((b.z-c.z)*(p.x-c.x)+(c.x-b.x)*(p.y-c.z))/det;
            float v=((c.z-a.z)*(p.x-c.x)+(a.x-c.x)*(p.y-c.z))/det;
            if(u<0||v<0||u+v>1)return null;
            return u*a.y+v*b.y+(1-u-v)*c.y;
        }
    }
}
#endif
