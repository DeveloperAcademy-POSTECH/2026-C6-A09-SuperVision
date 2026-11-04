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
        Quaternion markerTargetRotation = Quaternion.identity;
        float previousProgress = -1;
        TextMesh percentage;
        Material template;
        const float ModelScale = .175f; // 70% of the previous size.
        public void Initialize(Pose placement, float wallDepth, Material material)
        {
            template = material;
            var facing=placement.rotation;
            var forward=facing*Vector3.forward;
            float depth=Mathf.Min(1,Mathf.Max(.15f,wallDepth-.24f));
            transform.SetPositionAndRotation(placement.position+facing*new Vector3(.34f,-.55f,depth),Quaternion.LookRotation(-forward));
            transform.localScale = Vector3.one * ModelScale;
            var prefab = Resources.Load<GameObject>("DioramaMinimap");
            if (prefab == null) throw new System.InvalidOperationException("Diorama minimap prefab missing");
            var model = Instantiate(prefab, transform, false);
            geometry = new MountainMapGeometry { route = model.GetComponent<DioramaMapAsset>().route };
            restingRotation = transform.rotation;
            var lime=new Color(.78f,.96f,.38f);
            for(int i=1;i<geometry.route.Length;i++) {
                var path=Primitive(PrimitiveType.Cube,"Route",Color.gray);PoseRod(path,geometry.route[i-1],geometry.route[i],.018f);
                fills.Add(Primitive(PrimitiveType.Cube,"Climbed route",lime));
            }
            marker=new GameObject("Current position").transform;
            marker.SetParent(transform,false);
            var markerPrefab=Resources.Load<GameObject>("MinimapPositionMarker");
            if(markerPrefab!=null) Instantiate(markerPrefab,marker,false);
            else {
                var fallback=Primitive(PrimitiveType.Sphere,"Temporary position marker",lime);
                fallback.SetParent(marker,false);fallback.localScale=Vector3.one*.11f;
            }
            var label=new GameObject("Progress percentage");label.transform.SetParent(transform,false);
            label.transform.localPosition=new Vector3(0,-.18f,.25f);label.transform.localRotation=Quaternion.Euler(0,180,0);
            percentage=label.AddComponent<TextMesh>();percentage.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            percentage.anchor=TextAnchor.MiddleCenter;percentage.alignment=TextAlignment.Center;percentage.fontSize=80;percentage.characterSize=.045f;percentage.color=Color.white;
            label.GetComponent<MeshRenderer>().sharedMaterial=percentage.font.material;
            ShowProgress(0);
        }
        Quaternion restingRotation;
        public static Quaternion BillboardRotation(Quaternion rest, Vector3 mapPosition, Vector3 headPosition) {
            var direction = headPosition - mapPosition; direction.y = 0;
            if (direction.sqrMagnitude < .0001f) return rest;
            return Quaternion.Slerp(rest, Quaternion.LookRotation(direction), .5f);
        }
        public void UpdateBillboard(Vector3 headPosition, float deltaTime) {
            var target = BillboardRotation(restingRotation, transform.position, headPosition);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, 1 - Mathf.Exp(-6 * Mathf.Max(0, deltaTime)));
        }
        // Arrow prefab convention: +Y is the tip; +Z faces away from the map.
        public static Quaternion MarkerRotation(MountainMapGeometry map, float progress, Quaternion fallback) {
            if (map?.route == null || map.route.Length < 2) return fallback;
            float length = 0;
            for (int i = 1; i < map.route.Length; i++) length += Vector3.Distance(map.route[i-1], map.route[i]);
            if (length < .0001f) return fallback;
            float window = Mathf.Min(.5f, .04f / length);
            var tangent = map.PointAt(Mathf.Clamp01(progress + window)) - map.PointAt(Mathf.Clamp01(progress - window));
            if (tangent.sqrMagnitude < .0000001f) return fallback;
            tangent.Normalize();
            var facing = Vector3.ProjectOnPlane(Vector3.forward, tangent);
            if (facing.sqrMagnitude < .0001f) facing = Vector3.ProjectOnPlane(fallback * Vector3.forward, tangent);
            if (facing.sqrMagnitude < .0001f) facing = Vector3.ProjectOnPlane(Vector3.up, tangent);
            return Quaternion.LookRotation(facing.normalized, tangent);
        }
        void LateUpdate() {
            if (marker != null)
                marker.localRotation = Quaternion.Slerp(marker.localRotation, markerTargetRotation, 1 - Mathf.Exp(-12 * Time.unscaledDeltaTime));
#if UNITY_VISIONOS && !UNITY_EDITOR
            var head = Camera.main;
            if (head != null) UpdateBillboard(head.transform.position, Time.unscaledDeltaTime);
#endif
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
            markerTargetRotation = MarkerRotation(geometry, progress, markerTargetRotation);
            // Initial placement and restart must not carry a previous course direction.
            if (previousProgress < 0 || progress < previousProgress)
                marker.localRotation = markerTargetRotation;
            previousProgress = progress;
            percentage.text=Mathf.FloorToInt(progress*100)+"%";
        }
        void OnDestroy() { foreach(var m in materials)Destroy(m);foreach(var m in meshes)Destroy(m); }
    }
}
#endif
