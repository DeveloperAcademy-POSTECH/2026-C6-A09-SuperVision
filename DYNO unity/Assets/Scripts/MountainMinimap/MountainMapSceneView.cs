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
        readonly List<Transform> paths = new List<Transform>();
        readonly List<Bounds> sceneryBounds = new List<Bounds>();
        float markerRadius, groundTop;
        Vector3 markerRoutePosition;
        readonly List<Bounds> markerOccluders = new List<Bounds>();
        readonly List<Transform> fills = new List<Transform>();
        MountainMapGeometry geometry;
        Transform marker;
        Quaternion markerTargetRotation = Quaternion.identity;
        float previousProgress = -1;
        TextMesh percentage;
        Material template;
        const float ModelScale = .175f; // 70% of the previous size.
        public void GetHoverSurface(out Vector3 center, out Vector2 size) {
            var bounds = sceneryBounds[0];
            foreach (var item in sceneryBounds) bounds.Encapsulate(item);
            center = transform.TransformPoint(new Vector3(bounds.center.x, bounds.center.y, bounds.max.z + .03f));
            size = new Vector2(bounds.size.x * ModelScale, bounds.size.y * ModelScale);
        }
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
            groundTop = float.NegativeInfinity;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) {
                var bounds = LocalBounds(renderer, transform);
                sceneryBounds.Add(bounds);
                if (renderer.name == "Ground_Surface") groundTop = bounds.max.y;
            }
            markerOccluders.AddRange(sceneryBounds);
            for (int i=1;i<geometry.route.Length;i++) {
                var b=new Bounds(geometry.route[i-1],Vector3.zero); b.Encapsulate(geometry.route[i]); b.Expand(.05f); markerOccluders.Add(b);
            }
            var lime=new Color(.78f,.96f,.38f);
            for(int i=1;i<geometry.route.Length;i++) {
                paths.Add(Primitive(PrimitiveType.Cube,"Route",new Color(.42f,.42f,.42f)));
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
            markerRadius = .055f;
            foreach (var renderer in marker.GetComponentsInChildren<Renderer>()) {
                var bounds = LocalBounds(renderer, marker);
                markerRadius = Mathf.Max(markerRadius, bounds.center.magnitude + bounds.extents.magnitude);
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
            if (head != null) {
                UpdateBillboard(head.transform.position, Time.unscaledDeltaTime);
                var eye=transform.InverseTransformPoint(head.transform.position);
                marker.localPosition=VisibleMarkerPosition(markerRoutePosition,eye,markerRadius,markerOccluders,out float scale);
                marker.localScale=Vector3.one*scale;
            }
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
        public static Bounds LocalBounds(Renderer renderer, Transform space) {
            var source = renderer.localBounds;
            var matrix = space.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            var bounds = new Bounds(matrix.MultiplyPoint3x4(source.center), Vector3.zero);
            for (int x=-1;x<=1;x+=2) for (int y=-1;y<=1;y+=2) for (int z=-1;z<=1;z+=2)
                bounds.Encapsulate(matrix.MultiplyPoint3x4(source.center+Vector3.Scale(source.extents,new Vector3(x,y,z))));
            return bounds;
        }
        // A rotation-independent sphere encloses the entire marker, including during smoothing.
        public static Vector3 ClearMarkerPosition(Vector3 point, float radius, float floor, IList<Bounds> scenery) {
            const float margin = .025f;
            point.y = Mathf.Max(point.y, floor + radius + margin);
            point.z += radius + margin;
            foreach (var bounds in scenery) {
                if (point.x+radius < bounds.min.x || point.x-radius > bounds.max.x ||
                    point.y+radius < bounds.min.y || point.y-radius > bounds.max.y) continue;
                point.z = Mathf.Max(point.z, bounds.max.z + radius + margin);
            }
            return point;
        }
        // Move along the viewing ray, preserving the projected progress position and size.
        // Ordinary depth testing remains enabled, so hands and game objects can still occlude it.
        public static Vector3 VisibleMarkerPosition(Vector3 point, Vector3 eye, float radius, IList<Bounds> occluders, out float scale) {
            var delta=point-eye; float distance=delta.magnitude;
            scale=1;
            if(distance<.0001f) return point;
            var ray=new Ray(eye,delta/distance); float visibleDistance=distance;
            foreach(var source in occluders) {
                var expanded=source; expanded.Expand(2*(radius+.025f));
                if(expanded.IntersectRay(ray,out float hit) && hit>0)
                    visibleDistance=Mathf.Min(visibleDistance,Mathf.Max(.001f,hit-.025f));
            }
            scale=visibleDistance/distance;
            return eye+ray.direction*visibleDistance;
        }
        static void PoseRod(Transform rod,Vector3 a,Vector3 b,float width) {
            var delta=b-a;rod.localPosition=(a+b)*.5f;rod.localScale=new Vector3(width,Mathf.Max(.0001f,delta.magnitude),width);
            if(delta.sqrMagnitude>.0000001f)rod.localRotation=Quaternion.FromToRotation(Vector3.up,delta);
        }
        public void ShowProgress(float progress) {
            progress=Mathf.Clamp01(progress);float distance=0;
            for(int i=1;i<geometry.route.Length;i++)distance+=Vector3.Distance(geometry.route[i-1],geometry.route[i]);
            var routePoint = geometry.PointAt(progress);
            markerRoutePosition = ClearMarkerPosition(routePoint, markerRadius, groundTop, sceneryBounds);
            marker.localPosition = markerRoutePosition;
            float current = progress * distance, walked = 0;
            float gap = markerRadius + .035f + Mathf.Abs(marker.localPosition.y-routePoint.y);
            for(int i=1;i<geometry.route.Length;i++) {
                var a=geometry.route[i-1];var b=geometry.route[i];float length=Vector3.Distance(a,b);
                float completedEnd = Mathf.Clamp(current-gap-walked, 0, length);
                float futureStart = Mathf.Clamp(current+gap-walked, 0, length);
                fills[i-1].gameObject.SetActive(completedEnd > .0001f);
                paths[i-1].gameObject.SetActive(length-futureStart > .0001f);
                if (completedEnd > .0001f) PoseRod(fills[i-1],a+Vector3.forward*.006f,Vector3.Lerp(a,b,completedEnd/length)+Vector3.forward*.006f,.022f);
                if (length-futureStart > .0001f) PoseRod(paths[i-1],Vector3.Lerp(a,b,futureStart/length),b,.012f);
                walked += length;
            }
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
