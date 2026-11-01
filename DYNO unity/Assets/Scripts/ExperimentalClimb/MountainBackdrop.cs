#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace SuperVision.ExperimentalClimb
{
    // Replaceable, stationary scenery in the initial head frame; never part of the climbing root.
    public sealed class MountainBackdrop : MonoBehaviour
    {
        readonly List<Mesh> meshes=new List<Mesh>();
        Material material;
        public void Build(int seed)
        {
            material=new Material(Resources.Load<Shader>("MountainBackdrop"));
            const int segments=72, rings=16;
            var vertices=new List<Vector3>();var colors=new List<Color>();var indices=new List<int>();
            for(int row=0;row<=rings;row++) {
                float elevation=Mathf.Lerp(-Mathf.PI/2,Mathf.PI/2,(float)row/rings);
                var color=elevation<0?Color.Lerp(new Color(.22f,.35f,.32f),new Color(.79f,.85f,.81f),Mathf.Clamp01(1+elevation)):
                    Color.Lerp(new Color(.79f,.85f,.81f),new Color(.28f,.55f,.72f),Mathf.Sin(elevation));
                for(int col=0;col<=segments;col++) {
                    float angle=(float)col/segments*Mathf.PI*2;
                    vertices.Add(new Vector3(Mathf.Sin(angle)*Mathf.Cos(elevation),Mathf.Sin(elevation),Mathf.Cos(angle)*Mathf.Cos(elevation))*80);
                    colors.Add(color);
                    if(row<rings && col<segments){int a=row*(segments+1)+col;indices.AddRange(new[]{a,a+1,a+segments+2,a,a+segments+2,a+segments+1});}
                }
            }
            Add("Sky gradient",vertices,colors,indices);
            for(int layer=0;layer<3;layer++) {
                float radius=65-layer*15;
                vertices=new List<Vector3>();colors=new List<Color>();indices=new List<int>();
                float phase=(seed%997)*.01f+layer*1.7f;
                Color color=layer==0?new Color(.49f,.64f,.66f):layer==1?new Color(.33f,.51f,.50f):new Color(.20f,.38f,.32f);
                Vector3 Point(int col,bool top) {
                    float a=col*Mathf.PI*2/segments;
                    float height=layer==0?5:layer==1?-1:-7;
                    height+=Mathf.Sin(a*5+phase)*3+Mathf.Sin(a*11+phase)*2+Mathf.Sin(a*19+phase)*.7f;
                    return new Vector3(Mathf.Sin(a)*radius,top?height:-35,Mathf.Cos(a)*radius);
                }
                for(int col=0;col<segments;col++) {
                    int start=vertices.Count;
                    vertices.AddRange(new[]{Point(col,false),Point(col,true),Point(col+1,true),Point(col+1,false)});
                    float shade=.92f+.08f*Mathf.Sin(col*1.3f+phase);
                    for(int i=0;i<4;i++)colors.Add(color*shade);
                    indices.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
                }
                Add("Mountain layer "+layer,vertices,colors,indices);
            }
        }
        void Add(string name,List<Vector3> vertices,List<Color> colors,List<int> indices)
        {
            var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();meshes.Add(mesh);
            var obj=new GameObject(name);obj.transform.SetParent(transform,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
        }
        public void SetReveal(float value){if(material!=null)material.SetFloat("_Reveal",value);}
        void OnDestroy(){foreach(var mesh in meshes)Destroy(mesh);if(material!=null)Destroy(material);}
    }
}
#endif
