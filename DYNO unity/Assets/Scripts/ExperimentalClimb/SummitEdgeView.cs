#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb
{
    // Static worn chalk on the actual top/front junction; independent of hold VFX.
    public sealed class SummitEdgeView : MonoBehaviour
    {
        Mesh mesh;Material material;
        public void Build(Vector3 a,Vector3 b,float frontSlopeY)
        {
            var vertices=new List<Vector3>();var colors=new List<Color>();
            var random=new System.Random(36);
            void Quad(Vector3 p,Vector3 q,Vector3 r,Vector3 s,Color c) {
                vertices.AddRange(new[]{p,q,r,p,r,s});for(int k=0;k<6;k++)colors.Add(c);
            }
            // Two rough bands wrap the corner. Small gaps and variable width read as wear.
            for(int i=0;i<100;i++) {
                float t=i/100f,next=(i+.78f+(float)random.NextDouble()*.2f)/100f;
                var p=Vector3.Lerp(a,b,t);var q=Vector3.Lerp(a,b,next);
                float width=.009f+(float)random.NextDouble()*.025f;
                var c=new Color(1,1,1,.4f+(float)random.NextDouble()*.55f);
                Quad(p+Vector3.up*.002f,q+Vector3.up*.002f,q+new Vector3(0,.002f,width),p+new Vector3(0,.002f,width*.7f),c);
                Quad(p+Vector3.back*.003f,p+new Vector3(0,-width,-width*frontSlopeY-.003f),q+new Vector3(0,-width*.8f,-width*.8f*frontSlopeY-.003f),q+Vector3.back*.003f,c);
            }
            mesh=new Mesh{name="Worn summit chalk"};mesh.SetVertices(vertices);mesh.SetColors(colors);
            var triangles=new int[vertices.Count];for(int i=0;i<triangles.Length;i++)triangles[i]=i;
            mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
            material=new Material(Resources.Load<Shader>("SummitChalk"));
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
        }
        public void SetReveal(float value){if(material!=null)material.SetFloat("_Reveal",value);}
        void OnDestroy(){if(mesh!=null)Destroy(mesh);if(material!=null)Destroy(material);}
    }
}
#endif
