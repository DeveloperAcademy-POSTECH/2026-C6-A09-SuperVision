#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb
{
    // Only presentation geometry. Layout poses, facet normals and summit gameplay remain inputs.
    public static class NaturalCliffMesh
    {
        public sealed class Result { public Mesh Mesh; public Vector3[] Left,Right,FoldLeft,FoldRight,Rim; }
        public static Result Build(SeededClimbLayout layout, CliffStyle style, float summit)
        {
            float bottom=layout.Bounds.min.y-style.bottomMargin;
            float coreLeft=layout.Bounds.min.x-.62f,coreRight=layout.Bounds.max.x+.72f;
            float shoulder=Mathf.Max(style.sideMargin,style.mountainShoulderWidth);
            float left=coreLeft-shoulder,right=coreRight+shoulder;
            float back=layout.Bounds.max.z+style.summitDepth;
            var xs=new SortedSet<float>{left,right,coreLeft,coreRight};
            var ys=new SortedSet<float>{bottom,summit};
            // Large joint boundaries are unrelated to the height/order of holds.
            foreach(float t in new[]{.18f,.42f,.68f,.84f})ys.Add(Mathf.Lerp(bottom,summit,t));
            foreach(float side in new[]{.10f,.16f,.17f,.25f,.33f,.46f,.61f,.66f,.67f,.72f,.78f,.80f,.90f,.94f}) {
                xs.Add(coreLeft-shoulder*side);xs.Add(coreRight+shoulder*side);
            }
            // Mount rectangles are explicit grid boundaries, so triangles cannot cut across them.
            for(float x=left+.24f;x<right-.05f;x+=.24f)xs.Add(x);
            for(float y=bottom+.23f;y<summit-.05f;y+=.23f)ys.Add(y);
            for(int h=0;h<layout.Count;h++) {
                var p=layout[h].position;xs.Add(p.x-.09f);xs.Add(p.x+.09f);
                ys.Add(p.y-.065f);ys.Add(p.y+.065f);
            }
            // Avoid nearly coincident sampling lines; protected rectangle boundaries take priority.
            var xValues=Compact(xs,.005f);var yValues=Compact(ys,.001f);
            int nx=xValues.Count,ny=yValues.Count;
            var front=new Vector3[ny,nx];var rear=new Vector3[ny,nx];
            float PlaneDepth(float x,float y) {
                for(int i=0;i<layout.Facets.Count;i++) {
                    var f=layout.Facets[i];
                    if(y<=f.Top||i==layout.Facets.Count-1)return f.Depth(x,y);
                    var next=layout.Facets[i+1];
                    if(y<next.Bottom)return Mathf.Lerp(f.Depth(x,y),next.Depth(x,y),Mathf.InverseLerp(f.Top,next.Bottom,y));
                }
                return layout.Bounds.center.z;
            }
            for(int row=0;row<ny;row++)for(int col=0;col<nx;col++) {
                float x=xValues[col],y=yValues[row],t=Mathf.InverseLerp(bottom,summit,y);
                float side=x<coreLeft?(coreLeft-x)/shoulder:x>coreRight?(x-coreRight)/shoulder:0;
                // Straight fractured escarpments with a few broad changes of plane.
                // No sinusoidal taper or radial mountain envelope.
                bool isLeft=x<coreLeft;
                float taper=isLeft?Profile(t,1.02f,1.09f,.98f,1.01f,.91f):Profile(t,1.07f,.98f,1.04f,.94f,1.00f);
                float actualX=x<coreLeft?coreLeft+(x-coreLeft)*taper:x>coreRight?coreRight+(x-coreRight)*taper:x;
                float joint=isLeft?side+.23f*t:side-.16f*t;
                float recess=isLeft?.45f*Ramp(joint,.16f,.25f)+.16f*Ramp(joint,.67f,.90f):.28f*Ramp(joint,.33f,.46f)+.40f*Ramp(joint,.72f,.80f);
                recess*=Mathf.Lerp(.45f,1,Ramp(t,.10f,.48f));
                // Intersecting planar cuts and narrow recesses suggest fractured rock rather than waves.
                float plane=Mathf.Max(-.12f+.10f*x+.025f*y,.08f-.07f*x-.035f*y);
                float fissure=.13f*Mathf.Max(0,1-Mathf.Abs(x-.19f*y-1.05f)/.10f);
                float mountain=layout.Bounds.center.z+plane+(recess+fissure)*(style.mountainRelief/.35f);
                float support=0,planeSum=0,weightSum=0;
                for(int h=0;h<layout.Count;h++) {
                    var p=layout[h].position;
                    float dx=Mathf.Max(0,Mathf.Abs(x-p.x)-.095f);
                    float dy=Mathf.Max(0,Mathf.Abs(y-p.y)-.066f);
                    float weight=1-Mathf.SmoothStep(0,1,Mathf.Sqrt(dx*dx+dy*dy)/.38f);
                    float planeZ=layout.FacetFor(h).Depth(x,y);
                    if(weight>=.999999f){support=1;planeSum=planeZ;weightSum=1;break;}
                    support=Mathf.Max(support,weight);
                    float influence=weight*weight*weight*weight;planeSum+=planeZ*influence;weightSum+=influence;
                }
                float depth=weightSum>0?Mathf.Lerp(mountain,planeSum/weightSum,support):mountain;
                // Keep the complete top edge and landing plateau on the established summit contract.
                float topBlend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(summit-.24f,summit,y));
                float topDepth=Mathf.Lerp(PlaneDepth(x,y),mountain,Mathf.Clamp01(side*4));
                depth=Mathf.Lerp(depth,topDepth,topBlend);
                // Finish the outermost broken edge on one plane; short mount sampling rows
                // must not introduce depth spikes into the silhouette.
                float outerDepth=layout.Bounds.center.z+style.sideTurnDepth+.17f+.03f*(y-bottom);
                depth=Mathf.Lerp(depth,outerDepth,Ramp(side,.88f,1));
                depth=Mathf.Min(depth,back-.25f);
                // Broken terraces end abruptly at unequal heights on either side of the climbing face.
                float shoulderDrop=Mathf.Min(summit-bottom,6f)*(isLeft?
                    .07f*side+.30f*Ramp(side,.10f,.17f)+.05f*Ramp(side,.78f,.94f):
                    .18f*side+.08f*Ramp(side,.61f,.66f));
                float actualY=y-t*shoulderDrop;
                front[row,col]=new Vector3(actualX,actualY,depth);rear[row,col]=new Vector3(actualX,actualY,back);
            }
            var vertices=new List<Vector3>();
            void Tri(Vector3 a,Vector3 b,Vector3 c){vertices.Add(a);vertices.Add(b);vertices.Add(c);}
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool flip){if(flip){Tri(a,b,d);Tri(b,c,d);}else{Tri(a,b,c);Tri(a,c,d);}}
            for(int r=0;r<ny-1;r++)for(int c=0;c<nx-1;c++) {
                Quad(front[r,c],front[r+1,c],front[r+1,c+1],front[r,c+1],(r+c)%2==0);
                Quad(rear[r,c+1],rear[r+1,c+1],rear[r+1,c],rear[r,c],false);
            }
            for(int r=0;r<ny-1;r++) {
                Quad(rear[r,0],rear[r+1,0],front[r+1,0],front[r,0],false);
                Quad(front[r,nx-1],front[r+1,nx-1],rear[r+1,nx-1],rear[r,nx-1],false);
            }
            for(int c=0;c<nx-1;c++) {
                Quad(front[ny-1,c],rear[ny-1,c],rear[ny-1,c+1],front[ny-1,c+1],false);
                Quad(front[0,c+1],rear[0,c+1],rear[0,c],front[0,c],false);
            }
            var mesh=new Mesh{name="Natural cliff and protected summit"};
            if(vertices.Count>65535)mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(vertices);var indices=new int[vertices.Count];for(int i=0;i<indices.Length;i++)indices[i]=i;
            mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            var result=new Result{Mesh=mesh,Left=new Vector3[ny],Right=new Vector3[ny],FoldLeft=new Vector3[ny],FoldRight=new Vector3[ny],Rim=new Vector3[nx*2]};
            int lc=0,rc=0;for(int c=0;c<nx;c++) {
                if(Mathf.Abs(xValues[c]-coreLeft)<Mathf.Abs(xValues[lc]-coreLeft))lc=c;
                if(Mathf.Abs(xValues[c]-coreRight)<Mathf.Abs(xValues[rc]-coreRight))rc=c;
            }
            for(int r=0;r<ny;r++){result.FoldLeft[r]=front[r,lc];result.FoldRight[r]=front[r,rc];result.Left[r]=front[r,0];result.Right[r]=front[r,nx-1];}
            for(int c=0;c<nx;c++){result.Rim[c]=front[ny-1,c];result.Rim[nx+c]=rear[ny-1,nx-1-c];}
            return result;
        }
        static float Ramp(float value,float start,float end)=>Mathf.Clamp01((value-start)/(end-start));
        static float Profile(float t,float a,float b,float c,float d,float e)
        {
            if(t<.18f)return Mathf.Lerp(a,b,t/.18f);
            if(t<.42f)return Mathf.Lerp(b,c,(t-.18f)/.24f);
            if(t<.68f)return Mathf.Lerp(c,d,(t-.42f)/.26f);
            return Mathf.Lerp(d,e,(t-.68f)/.32f);
        }
        static List<float> Compact(SortedSet<float> values,float step)
        {
            var rounded=new SortedSet<float>();
            foreach(float v in values)rounded.Add(Mathf.Round(v/step)*step);
            var result=new List<float>{values.Min};
            foreach(float v in rounded)if(v-values.Min>=step && values.Max-v>=step)result.Add(v);
            result.Add(values.Max);
            return result;
        }
    }
}
#endif
