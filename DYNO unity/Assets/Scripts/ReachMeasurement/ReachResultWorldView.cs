using System;
using System.Collections.Generic;
using SuperVision.Climbing;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// Metre-scale geometry stays in the original measurement frame. Only the value
// label and the outline of the first marker rotate to remain legible.
public sealed class ReachResultWorldView : IDisposable
{
    [Serializable] public sealed class Path
    {
        public Vector3[] points;
        public int[] strokes;
        public Vector3 firstMark, secondMark;
        public bool hasDimension;
        public int centimeters;
    }
    [Serializable] public sealed class Data
    {
        public string key;
        public float[] worldFromMeasurement;
        public Path[] paths;
        public bool isBilateral;
    }
    static readonly Color[] Palette = {
        new Color(.55f,.91f,.95f), new Color(1f,.57f,.54f), new Color(.77f,.65f,.99f)
    };
    readonly Material[] inks = new Material[3];
    readonly Material rulerInk;
    readonly Texture2D badgeTexture;
    readonly Sprite badgeSprite;
    readonly List<LineRenderer>[] trails = { new List<LineRenderer>(), new List<LineRenderer>(), new List<LineRenderer>() };
    readonly Transform[] handHeightLabels = new Transform[2];
    GameObject root, ruler;
    Transform label, firstRing;
    string key;
    int selection = -1;

    public ReachResultWorldView(Material template)
    {
        for (int i = 0; i < inks.Length; i++) inks[i] = new Material(template) { color = Palette[i] };
        rulerInk = new Material(template) { color = Color.white };
        // The measurement can be viewed from either side as the wearer turns.
        foreach (var ink in inks) if (ink.HasProperty("_Cull")) ink.SetFloat("_Cull",0);
        if (rulerInk.HasProperty("_Cull")) rulerInk.SetFloat("_Cull",0);
        const int size = 64;
        badgeTexture = new Texture2D(size,size,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size*size];
        for (int y=0; y<size; y++) for (int x=0; x<size; x++) {
            float d = new Vector2(x-31.5f,y-31.5f).magnitude;
            pixels[y*size+x] = new Color(1,1,1,Mathf.Clamp01(32-d));
        }
        badgeTexture.SetPixels32(pixels); badgeTexture.Apply();
        badgeSprite = Sprite.Create(badgeTexture,new Rect(0,0,size,size),new Vector2(.5f,.5f),100,0,
                                    SpriteMeshType.FullRect,new Vector4(31,31,31,31));
    }

    // Local points are Swift's right-handed, -Z-forward coordinates.
    static Vector3 Local(Vector3 p) => new Vector3(p.x, p.y, -p.z);
    static Vector3 Column(float[] m, int i) => Local(new Vector3(m[i], m[i+1], m[i+2]));

    public void Show(Data result, int selected, Matrix4x4 demoAnchor, Transform viewer)
    {
        if (result.worldFromMeasurement == null || result.worldFromMeasurement.Length != 16 ||
            result.paths == null || result.paths.Length < 2 || result.paths.Length > trails.Length || string.IsNullOrEmpty(result.key)) { Clear(); return; }
        if (key != result.key) {
            Clear();
            key = result.key;
            var m = result.worldFromMeasurement;
            root = new GameObject("Measured palm paths");
            root.transform.SetPositionAndRotation(demoAnchor.MultiplyPoint3x4(Column(m,12)),
                Quaternion.LookRotation(demoAnchor.MultiplyVector(-Column(m,8)), demoAnchor.MultiplyVector(Column(m,4))));
            for (int i = 0; i < result.paths.Length; i++) {
                inks[i].color = result.isBilateral ? CourseHandColors.ForHand(i) : Palette[i];
                BuildTrail(result.paths[i], i, result.isBilateral ? .009f : .005f);
            }
            if (result.isBilateral) BuildHandHeights(result.paths);
        }
        if (!result.isBilateral && selection != selected) {
            selection = selected;
            for (int i = 0; i < trails.Length; i++) {
                float width = i == selected ? .011f : .0045f;
                foreach (var line in trails[i]) line.widthMultiplier = width;
                inks[i].color = i == selected ? Palette[i] : Color.Lerp(Palette[i], Color.gray, .27f);
            }
            if (ruler != null) ruler.SetActive(false);
            Release(ruler); ruler = null; label = null; firstRing = null;
            if (selected >= 0 && selected < result.paths.Length && result.paths[selected]?.hasDimension == true)
                BuildRuler(result.paths[selected], selected, result.paths.Length == 3 && selected == 0);
        }
        if (viewer != null) {
            Face(label, viewer);
            Face(firstRing, viewer);
            foreach (var heightLabel in handHeightLabels) Face(heightLabel, viewer);
        }
    }

    void BuildTrail(Path path, int index, float width)
    {
        if (path?.points == null || path.strokes == null || path.points.Length != path.strokes.Length) return;
        int first = 0;
        for (int end = 1; end <= path.points.Length; end++) {
            if (end < path.points.Length && path.strokes[end] == path.strokes[first]) continue;
            if (end - first >= 2) {
                var points = new Vector3[end-first];
                for (int i = first; i < end; i++) points[i-first] = Local(path.points[i]);
                trails[index].Add(Line("Palm trajectory " + index, root.transform, points, inks[index], width));
            } else {
                // A lone acquired sample is a dot, never a bridge over a tracking gap.
                Dot("Palm sample", root.transform, Local(path.points[first]), width, inks[index]);
            }
            first = end;
        }
    }

    void BuildHandHeights(Path[] paths)
    {
        const float depthOffset = .20f;
        const float sideOffset = .07f;
        // Unity's local +Z points away from the original viewer. Use one plane
        // behind both trails, anchored in the measurement frame.
        float furthest = 0f;
        foreach (var path in paths) {
            if (path == null) continue;
            if (path.points != null)
                foreach (var point in path.points) furthest = Mathf.Max(furthest, Local(point).z);
            if (path.hasDimension)
                furthest = Mathf.Max(furthest, Local(path.firstMark).z, Local(path.secondMark).z);
        }

        float depth = furthest + depthOffset;
        for (int i = 0; i < handHeightLabels.Length; i++) {
            var path = paths[i];
            if (path?.hasDimension != true) continue;
            var height = Child("Hand height " + i, root.transform).transform;
            var start = Local(path.firstMark);
            var peak = Local(path.secondMark);
            float outward = i == 0 ? -1f : 1f;
            float edge = i == 0 ? Mathf.Min(0f, start.x, peak.x) : Mathf.Max(0f, start.x, peak.x);
            float x = edge + outward * sideOffset;
            var lo = new Vector3(x, start.y, depth);
            var hi = new Vector3(x, peak.y, depth);
            var tick = Vector3.right * .012f;
            var ink = inks[i];
            Guide(start, lo, height);
            Line("Start tick", height, new[] { lo - tick, lo + tick }, ink, .0022f);
            if (peak.y > start.y) {
                Line("Height ruler", height, new[] { lo, hi }, ink, .0022f);
                Line("End tick", height, new[] { hi - tick, hi + tick }, ink, .0022f);
                Guide(peak, hi, height);
            }
            var badgeCenter = (lo + hi) * .5f + Vector3.right * (outward * .065f);
            handHeightLabels[i] = ValueLabel(height, badgeCenter, path.centimeters);
        }
    }

    void BuildRuler(Path path, int index, bool horizontal)
    {
        ruler = Child("Selected measurement", root.transform);
        var a = Local(path.firstMark); var b = Local(path.secondMark);
        var mid = (a + b) * .5f;
        float depth = Mathf.Min(a.z,b.z) - .025f;
        var rail = horizontal ? new Vector3(mid.x, Mathf.Min(a.y,b.y)-.055f, depth)
                              : new Vector3(mid.x-.035f, mid.y, depth);
        var lo = horizontal ? new Vector3(a.x,rail.y,rail.z) : new Vector3(rail.x,a.y,rail.z);
        var hi = horizontal ? new Vector3(b.x,rail.y,rail.z) : new Vector3(rail.x,b.y,rail.z);
        var cross = (horizontal ? Vector3.up : Vector3.right) * .012f;
        Vector3 midpoint = (lo+hi)*.5f;
        bool insetBadge = !horizontal && hi.y-lo.y > .08f;
        if (insetBadge) {
            Line("Lower ruler",ruler.transform,new[]{lo,midpoint-Vector3.up*.022f},rulerInk,.0022f);
            Line("Upper ruler",ruler.transform,new[]{midpoint+Vector3.up*.022f,hi},rulerInk,.0022f);
        } else Line("Axis ruler",ruler.transform,new[]{lo,hi},rulerInk,.0022f);
        Line("Start tick",ruler.transform,new[]{lo-cross,lo+cross},rulerInk,.0022f);
        Line("End tick",ruler.transform,new[]{hi-cross,hi+cross},rulerInk,.0022f);
        Guide(a,lo,ruler.transform); Guide(b,hi,ruler.transform);
        firstRing = Child("First measuring point",ruler.transform).transform;
        firstRing.localPosition = a;
        var circle = new Vector3[32];
        for (int i=0; i<circle.Length; i++) {
            float t = 2 * Mathf.PI * i / circle.Length;
            circle[i] = new Vector3(Mathf.Cos(t),Mathf.Sin(t),0) * .011f;
        }
        var ring = Line("Outlined point",firstRing,circle,inks[index],.003f);
        ring.alignment = LineAlignment.TransformZ; ring.loop = true;
        Dot("Second measuring point",ruler.transform,b,.023f,inks[index]);
        var badgeOffset = horizontal ? Vector3.up*.032f : insetBadge ? Vector3.zero : Vector3.left*.068f;
        label = ValueLabel(ruler.transform, midpoint+badgeOffset-Vector3.forward*.006f, path.centimeters);
    }

    void Guide(Vector3 from, Vector3 to, Transform parent)
    {
        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from,to)/.019f),1,128);
        for (int i=0; i<steps; i++)
            Line("Projection",parent,new[]{Vector3.Lerp(from,to,(float)i/steps),
                 Vector3.Lerp(from,to,(i+.4f)/steps)},rulerInk,.0013f);
    }

    Transform ValueLabel(Transform parent, Vector3 at, int centimeters)
    {
        var panel = new GameObject("Measurement value",typeof(RectTransform),typeof(Canvas),typeof(Image));
        panel.transform.SetParent(parent,false); panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)panel.transform;
        rect.sizeDelta = new Vector2(154,58); rect.localPosition = at; rect.localScale = Vector3.one*.00065f;
        var background = panel.GetComponent<Image>(); background.sprite = badgeSprite; background.type = Image.Type.Sliced;
        background.color = new Color(.24f,.24f,.27f,.90f); background.raycastTarget = false;
        var text = new GameObject("Centimetres",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
        text.transform.SetParent(panel.transform,false);
        text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.font = Resources.Load<Font>("ReachProgress/NanumGothic-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 34; text.color = Color.white; text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false; text.text = centimeters + " cm";
        return rect;
    }

    static void Face(Transform face, Transform viewer)
    {
        if (face == null) return;
        var direction = face.position - viewer.position;
        if (direction.sqrMagnitude > .00001f)
            face.rotation = Quaternion.LookRotation(direction, Mathf.Abs(direction.normalized.y) > .99f ? viewer.up : Vector3.up);
    }
    static GameObject Child(string name, Transform parent)
    {
        var obj = new GameObject(name); obj.transform.SetParent(parent,false); return obj;
    }
    static void Dot(string name, Transform parent, Vector3 p, float size, Material ink)
    {
        var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dot.name = name; dot.transform.SetParent(parent,false); dot.transform.localPosition = p;
        dot.transform.localScale = Vector3.one * size; dot.GetComponent<Renderer>().sharedMaterial = ink;
        var collider = dot.GetComponent<Collider>(); collider.enabled = false; Release(collider);
    }
    static LineRenderer Line(string name, Transform owner, Vector3[] points, Material ink, float width)
    {
        var line = Child(name,owner).AddComponent<LineRenderer>();
        line.sharedMaterial = ink; line.useWorldSpace = false; line.widthMultiplier = width;
        line.numCornerVertices = 3; line.numCapVertices = 3; line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
        line.positionCount = points.Length; line.SetPositions(points);
        return line;
    }

    void Clear()
    {
        if (root != null) root.SetActive(false);
        Release(root); root = null; ruler = null; label = null; firstRing = null; key = null; selection = -1;
        foreach (var lines in trails) lines.Clear();
        Array.Clear(handHeightLabels, 0, handHeightLabels.Length);
    }
    public void Dispose()
    {
        Clear(); foreach (var ink in inks) Release(ink); Release(rulerInk); Release(badgeSprite); Release(badgeTexture);
    }
    static void Release(UnityEngine.Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value);
    }
}
