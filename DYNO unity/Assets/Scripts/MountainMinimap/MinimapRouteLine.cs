using UnityEngine;
namespace SuperVision.MountainMinimap {
    // The editor clips this ribbon onto the rock triangles. No runtime surface raycasts.
    public sealed class MinimapRouteLine : MonoBehaviour {
        Mesh mesh;
        Material material;
        Color[] colors;
        Vector2[] samples;
        float[] distances;
        public void Initialize(Mesh surface,Vector3[] points) {
            if(surface==null)throw new System.InvalidOperationException("Bake minimap ribbon before building");
            mesh=Instantiate(surface);samples=mesh.uv;colors=new Color[mesh.vertexCount];
            distances=new float[points.Length];
            for(int i=1;i<points.Length;i++)distances[i]=distances[i-1]+Vector3.Distance(points[i-1],points[i]);
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            material=new Material(Resources.Load<Shader>("MinimapCallout"));
            var renderer=gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            SetProgress(0);
        }
        public void SetProgress(float progress) {
            float sample=Mathf.Clamp01(progress)*(distances.Length-1);int index=Mathf.Min((int)sample,distances.Length-2);
            float current=Mathf.Lerp(distances[index],distances[index+1],sample-index);
            for(int i=0;i<colors.Length;i++) {
                var color=samples[i].x<progress ? new Color(.78f,.96f,.38f) : new Color(.32f,.32f,.32f);
                color.a=Mathf.Clamp01((Mathf.Abs(samples[i].y-current)-.045f)/.012f);
                colors[i]=color;
            }
            mesh.colors=colors;
        }
        void OnDestroy(){Destroy(mesh);Destroy(material);}
    }
}
