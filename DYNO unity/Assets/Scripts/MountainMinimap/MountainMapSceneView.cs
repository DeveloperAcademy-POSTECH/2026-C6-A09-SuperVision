#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
namespace SuperVision.MountainMinimap
{
    // Independent world anchor: never parented to the head or moving cliff.
    public sealed class MountainMapSceneView : MonoBehaviour
    {
        readonly List<Material> materials = new List<Material>();
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<Transform> fills = new List<Transform>();
        MountainMapGeometry geometry;
        Transform marker;
        TextMesh percentage;
        Material template;
        const float ModelScale = .175f; // 70% of the previous size.
        public void Initialize(Transform head, float wallDepth, Material material)
        {
            template = material;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            var facing = Quaternion.LookRotation(forward);
            float depth = Mathf.Min(1, Mathf.Max(.35f, wallDepth - .24f));
            transform.SetPositionAndRotation(head.position + facing * new Vector3(.34f, -.55f, depth), Quaternion.LookRotation(-forward));
            transform.localScale = Vector3.one * ModelScale;
            geometry = MountainMapGeometry.Create();
            var palette = new[] { new Color(.27f,.37f,.26f), new Color(.42f,.50f,.34f), new Color(.57f,.62f,.46f), new Color(.91f,.91f,.91f) };
            for (int band=0; band<4; band++) {
                var vertices = new List<Vector3>();
                for(int i=0;i<geometry.triangles.Length;i+=3) {
                    var a=geometry.vertices[geometry.triangles[i]]; var b=geometry.vertices[geometry.triangles[i+1]]; var c=geometry.vertices[geometry.triangles[i+2]];
                    int color=(a.y+b.y+c.y)/3 > 1.18f ? 3 : (i/3)%3;
                    if(color==band)vertices.AddRange(new[]{a,b,c});
                }
                var indices=new int[vertices.Count]; for(int i=0;i<indices.Length;i++)indices[i]=i;
                var mesh=new Mesh { name="Minimap terrain" }; mesh.SetVertices(vertices); mesh.triangles=indices; mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
                var obj=new GameObject("Mountain surface");obj.transform.SetParent(transform,false);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;obj.AddComponent<MeshRenderer>().sharedMaterial=TerrainMaterial(palette[band]);
            }
            var lime=new Color(.78f,.96f,.38f);
            for(int i=1;i<geometry.route.Length;i++) {
                var path=Primitive(PrimitiveType.Cube,"Route",Color.gray);PoseRod(path,geometry.route[i-1],geometry.route[i],.018f);
                fills.Add(Primitive(PrimitiveType.Cube,"Climbed route",lime));
            }
            marker=Primitive(PrimitiveType.Sphere,"Current position",lime);marker.localScale=Vector3.one*.11f;
            var summit=geometry.route[geometry.route.Length-1];
            PoseRod(Primitive(PrimitiveType.Cube,"Summit pole",Color.white),summit,summit+Vector3.up*.22f,.015f);
            var flag=Primitive(PrimitiveType.Cube,"Summit flag",lime);flag.localPosition=summit+new Vector3(.07f,.18f,0);flag.localScale=new Vector3(.14f,.09f,.012f);
            var label=new GameObject("Progress percentage");label.transform.SetParent(transform,false);
            label.transform.localPosition=new Vector3(0,-.18f,.25f);label.transform.localRotation=Quaternion.Euler(0,180,0);
            percentage=label.AddComponent<TextMesh>();percentage.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            percentage.anchor=TextAnchor.MiddleCenter;percentage.alignment=TextAlignment.Center;percentage.fontSize=80;percentage.characterSize=.045f;percentage.color=Color.white;
            label.GetComponent<MeshRenderer>().sharedMaterial=percentage.font.material;
            ShowProgress(0);
        }
        Material TerrainMaterial(Color color) {
            var m = new Material(Resources.Load<Shader>("MountainMinimapSurface"));
            color.a = .8f;
            m.SetColor("_BaseColor", color);
            materials.Add(m);
            return m;
        }
        Material ColorMaterial(Color color) { var m=new Material(template);m.color=color;materials.Add(m);return m; }
        Transform Primitive(PrimitiveType type,string name,Color color) {
            var obj=GameObject.CreatePrimitive(type);obj.name=name;obj.transform.SetParent(transform,false);
            var collider=obj.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            obj.GetComponent<Renderer>().sharedMaterial=ColorMaterial(color);return obj.transform;
        }
        static void PoseRod(Transform rod,Vector3 a,Vector3 b,float width) {
            var delta=b-a;rod.localPosition=(a+b)*.5f;rod.localScale=new Vector3(width,Mathf.Max(.0001f,delta.magnitude),width);
            if(delta.sqrMagnitude>.0000001f)rod.localRotation=Quaternion.FromToRotation(Vector3.up,delta);
        }
        public void ShowProgress(float progress) {
            progress=Mathf.Clamp01(progress);float distance=0;
            for(int i=1;i<geometry.route.Length;i++)distance+=Vector3.Distance(geometry.route[i-1],geometry.route[i]);
            float remaining=progress*distance;
            for(int i=1;i<geometry.route.Length;i++) {
                var a=geometry.route[i-1];var b=geometry.route[i];float length=Vector3.Distance(a,b);
                float portion=length>0?Mathf.Clamp01(remaining/length):0;
                fills[i-1].gameObject.SetActive(portion>.001f);
                if(portion>0)PoseRod(fills[i-1],a+Vector3.forward*.006f,Vector3.Lerp(a,b,portion)+Vector3.forward*.006f,.028f);
                remaining-=length;
            }
            marker.localPosition=geometry.PointAt(progress)+Vector3.forward*.025f;
            percentage.text=Mathf.FloorToInt(progress*100)+"%";
        }
        void OnDestroy() { foreach(var m in materials)Destroy(m);foreach(var m in meshes)Destroy(m); }
    }
}
#endif
