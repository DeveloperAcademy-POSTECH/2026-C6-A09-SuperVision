#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
namespace SuperVision.MountainMinimap
{
    // Independent world anchor: never parented to the head or moving cliff.
    public sealed class MountainMapSceneView : MonoBehaviour
    {
        readonly List<Material> materials = new List<Material>();
        MinimapRouteLine routeLine;
        readonly List<Bounds> sceneryBounds = new List<Bounds>();
        DioramaMapAsset baked;
        Bounds focusBounds;
        readonly MinimapHeadFocus focus = new MinimapHeadFocus();
        MinimapProgressLabel label;
        public float FocusAlpha => focus.Alpha;
        public bool IntroPresentation { get; private set; }
        public Bounds ModelBounds => focusBounds;
        public void SetIntroPresentation(bool value) {
            IntroPresentation=value;
            focus.Reset();
            if(label!=null)label.SetAlpha(0);
        }
        MountainMapGeometry geometry;
        Transform marker;
        Quaternion markerTargetRotation = Quaternion.identity;
        float previousProgress = -1;
        Material template;
        public const float ModelScale = .105f; // 0.6 times the original 0.175 diorama size.
        public void Initialize(Pose placement, float wallDepth, Material material)
        {
            template = material;
            var facing=placement.rotation;
            var forward=facing*Vector3.forward;
            float depth=Mathf.Min(1,Mathf.Max(.15f,wallDepth-.24f))+.10f;
            var position=placement.position+facing*new Vector3(.29f,-.25f,depth);
            var towardHead=placement.position-position;towardHead.y=0;
            transform.SetPositionAndRotation(position,Quaternion.LookRotation(towardHead.sqrMagnitude>.0001f ? towardHead : -forward));
            transform.localScale = Vector3.one * ModelScale;
            var prefab = Resources.Load<GameObject>("DioramaMinimap");
            if (prefab == null) throw new System.InvalidOperationException("Diorama minimap prefab missing");
            var model = Instantiate(prefab, transform, false);
            baked=model.GetComponent<DioramaMapAsset>();
            if(baked.surfaceRoute==null || baked.surfaceRoute.Length<2 || baked.markerCenters.Length!=baked.surfaceRoute.Length || baked.markerRotations.Length!=baked.surfaceRoute.Length)
                throw new System.InvalidOperationException("Bake minimap surface before building");
            geometry = new MountainMapGeometry { route = baked.surfaceRoute };
            restingRotation = transform.rotation;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) {
                var bounds = LocalBounds(renderer, transform);
                sceneryBounds.Add(bounds);
            }
            var lime=new Color(.78f,.96f,.38f);
            routeLine=new GameObject("Surface route").AddComponent<MinimapRouteLine>();
            routeLine.transform.SetParent(transform,false);routeLine.Initialize(baked.surfaceRibbon,geometry.route);
            marker=new GameObject("Current position").transform;
            marker.SetParent(transform,false);
            var markerPrefab=Resources.Load<GameObject>("MinimapPositionMarker");
            if(markerPrefab!=null) Instantiate(markerPrefab,marker,false);
            else {
                var fallback=Primitive(PrimitiveType.Sphere,"Temporary position marker",lime);
                fallback.SetParent(marker,false);fallback.localScale=Vector3.one*.11f;
            }
            focusBounds=sceneryBounds[0];
            foreach(var b in sceneryBounds)focusBounds.Encapsulate(b);
            label=new GameObject("Head direction progress").AddComponent<MinimapProgressLabel>();
            label.transform.SetParent(transform,false);
            var rockBounds=focusBounds;
            foreach(var renderer in model.GetComponentsInChildren<Renderer>())if(renderer.name=="Cliff_Main_Rock")rockBounds=LocalBounds(renderer,transform);
            label.Initialize(rockBounds,focusBounds.center.z);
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
            var head=Camera.main;
            bool tracked=false;
#if UNITY_EDITOR
            tracked=head!=null;
#else
            InputDevices.GetDeviceAtXRNode(XRNode.Head).TryGetFeatureValue(CommonUsages.isTracked,out tracked);
#endif
            UpdateHeadPose(head!=null ? new Pose(head.transform.position,head.transform.rotation) : Pose.identity,tracked && head!=null,Time.unscaledDeltaTime);
        }
        public void UpdateHeadPose(Pose head,bool tracked,float deltaTime) {
            if(IntroPresentation) return;
            if(tracked) {
                UpdateBillboard(head.position,deltaTime);
                var bounds=focusBounds;
                if(focus.Active || focus.Alpha>0) bounds.Encapsulate(label.LocalBounds);
                bounds.Expand(focus.Active ? .32f : .18f);
                var ray=new Ray(transform.InverseTransformPoint(head.position),transform.InverseTransformDirection(head.rotation*Vector3.forward));
                focus.Step(true,MinimapHeadFocus.Contains(ray,bounds,focus.Active ? 12f : 8f),deltaTime);
            } else focus.Reset();
            if(label!=null)label.SetAlpha(focus.Alpha);
        }
        void OnDisable() { focus.Reset();if(label!=null)label.SetAlpha(0); }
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
        public void ShowProgress(float progress) {
            progress=Mathf.Clamp01(progress);
            float sample=progress*(geometry.route.Length-1);
            int index=Mathf.Min(Mathf.FloorToInt(sample),geometry.route.Length-2);
            float t=sample-index;
            marker.localPosition=Vector3.Lerp(baked.markerCenters[index],baked.markerCenters[index+1],t);
            markerTargetRotation=Quaternion.Slerp(baked.markerRotations[index],baked.markerRotations[index+1],t);
            // Exact baked surface orientation avoids dipping into rock during an unrelated rotation lag.
            marker.localRotation=markerTargetRotation;
            if(progress!=previousProgress)routeLine.SetProgress(progress);
            if(previousProgress>=0 && progress<previousProgress)focus.Reset();
            previousProgress=progress;
            label.SetProgress(progress);
        }
        void OnDestroy() { foreach(var m in materials)Destroy(m); }
    }
}
#endif
