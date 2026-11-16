#if UNITY_EDITOR
using System;
using System.IO;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEngine;

// Uses the product prefab and fade component. No hand tracking or gameplay simulation.
public sealed class SkyIslandLayoutPreview : EditorWindow
{
    PreviewRenderUtility preview;
    SkyIslandBackdrop backdrop;
    float ascent = 1f, yaw, pitch;
    bool animate = true;
    float motionTime;
    double lastMotionUpdate;
    const string LayoutPath = "Assets/Resources/SkyIslands/Backdrop.prefab";

    [MenuItem("Tools/SuperVision/Sky Islands/Open layout preview")]
    public static void Open() => GetWindow<SkyIslandLayoutPreview>("Sky islands");

    void EnsurePreview()
    {
        if (preview != null) return;
        SkyIslandAssetSetup.CreateBackdrop();
        preview = new PreviewRenderUtility();
        var root = Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(LayoutPath));
        preview.AddSingleGO(root);
        backdrop = root.GetComponent<SkyIslandBackdrop>();
        lastMotionUpdate = EditorApplication.timeSinceStartup;
        var sky = preview.camera.gameObject.AddComponent<Skybox>();
        sky.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Environment360/M_PureSky_4k.mat");
        preview.camera.clearFlags = CameraClearFlags.Skybox;
        preview.camera.nearClipPlane = .1f;
        preview.camera.farClipPlane = 150f;
        preview.camera.fieldOfView = 80f;
        preview.camera.transform.position = Vector3.zero;
        preview.lights[0].intensity = 1.25f;
        preview.lights[0].transform.rotation = Quaternion.Euler(40, 25, 0);
        preview.lights[1].intensity = .6f;
        preview.ambientColor = new Color(.43f, .47f, .48f);
    }

    void OnGUI()
    {
        EnsurePreview();
        EditorGUILayout.HelpBox("실제 배경 Prefab 미리보기 · 손 추적/게임 실행 불필요\n하늘은 최종 EXR 상태이며 숲·안개 전환과 실기기 밝기는 재현하지 않습니다.", MessageType.Info);
        ascent = EditorGUILayout.Slider("밧줄 상승 비율", ascent, 0, 1);
        yaw = EditorGUILayout.Slider("둘러보기 (좌우)", yaw, -180, 180);
        pitch = EditorGUILayout.Slider("둘러보기 (위아래)", pitch, -60, 60);
        animate = EditorGUILayout.Toggle("상하 부유 재생", animate);
        if (!animate) motionTime = EditorGUILayout.Slider("부유 시간 (초)", motionTime, 0, 60);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("배치 Prefab 열기")) AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(LayoutPath));
            if (GUILayout.Button("배치 새로고침")) { Cleanup(); EnsurePreview(); }
            if (GUILayout.Button("이미지 저장"))
            {
                var path = EditorUtility.SaveFilePanel("Save sky island preview", "", "sky-islands", "png");
                if (!string.IsNullOrEmpty(path)) Capture(path);
            }
        }
        var rect = GUILayoutUtility.GetRect(100, 10000, 200, 10000);
        if (Event.current.type != EventType.Repaint) return;
        ConfigureCamera(rect.width / Mathf.Max(1, rect.height));
        preview.BeginPreview(rect, GUIStyle.none);
        preview.Render(true);
        GUI.DrawTexture(rect, preview.EndPreview(), ScaleMode.StretchToFill, false);
    }

    void ConfigureCamera(float aspect)
    {
        backdrop.SetAscent(ascent);
        backdrop.SetMotionTime(ascent > backdrop.revealStart ? motionTime : 0);
        preview.camera.aspect = aspect;
        preview.camera.transform.rotation = Quaternion.Euler(-pitch, yaw, 0);
    }

    void Capture(string path)
    {
        EnsurePreview();
        ConfigureCamera(16f / 9);
        preview.BeginStaticPreview(new Rect(0, 0, 1600, 900));
        preview.Render(true);
        var texture = preview.EndStaticPreview();
        try { File.WriteAllBytes(path, texture.EncodeToPNG()); }
        finally { DestroyImmediate(texture); }
    }

    void Cleanup() { if (preview != null) preview.Cleanup(); preview = null; backdrop = null; }
    void OnEnable() => EditorApplication.update += UpdateMotion;
    void OnDisable()
    {
        EditorApplication.update -= UpdateMotion;
        Cleanup();
    }

    void UpdateMotion()
    {
        double now = EditorApplication.timeSinceStartup;
        if (animate && preview != null && ascent > backdrop.revealStart)
        {
            motionTime += (float)(now - lastMotionUpdate);
            Repaint();
        }
        lastMotionUpdate = now;
    }

    [MenuItem("Tools/SuperVision/Sky Islands/Verify and capture layout")]
    public static void VerifyAndCapture()
    {
        SkyIslandAssetSetup.CreateBackdrop();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LayoutPath);
        var root = Instantiate(prefab);
        try
        {
            var background = root.GetComponent<SkyIslandBackdrop>();
            var renderers = root.GetComponentsInChildren<Renderer>();
            Require(root.transform.childCount == 5 && renderers.Length == 5, "Five islands");
            var rightIsland = root.transform.Find("Island_02_07");
            Require(rightIsland != null && Vector3.Distance(rightIsland.localPosition, new Vector3(50, 4, 0)) < .001f,
                "Pointed right island lowered from 6m to 4m; course-right bearing unchanged");
            Require(Vector3.Distance(rightIsland.localScale, Vector3.one * 12) < .001f, "Right island width 12m");
            Require(root.transform.Find("Island_01_01") == null && root.transform.Find("Island_02_05") == null,
                "Overlapping front-right small island and rear-left small island removed");
            string[] sizeNames = { "Island_03_02", "Island_02_03", "Island_01_04", "Island_03_06", "Island_02_07" };
            float[] sizeWidths = { 10.5f, 8.25f, 18f, 16f, 12f };
            for (int i = 0; i < sizeNames.Length; i++)
            {
                var island = root.transform.Find(sizeNames[i]);
                Require(island != null && Vector3.Distance(island.localScale, Vector3.one * sizeWidths[i]) < .001f,
                    "Original size of remaining island: " + sizeNames[i]);
            }
            var angles = new System.Collections.Generic.List<float>();
            var modelCounts = new int[3];
            float minWidth = float.PositiveInfinity, maxWidth = 0;
            float minApparent = float.PositiveInfinity, maxApparent = 0;
            float minHeight = float.PositiveInfinity, maxHeight = float.NegativeInfinity;
            foreach (Transform island in root.transform)
            {
                var p = island.localPosition;
                float distance = new Vector2(p.x, p.z).magnitude;
                Require(distance >= 25, "Distant decorative islands");
                // Width is a diameter, not a radius. Check the actual expanded bounds
                // instead of rejecting the enlarged 18m island with distance + full width.
                foreach (var meshRenderer in island.GetComponentsInChildren<Renderer>())
                {
                    var bounds = meshRenderer.bounds;
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        Require((bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z))).magnitude < 80,
                            "Actual island bounds inside sky dome");
                }
                float width = island.localScale.x;
                minWidth = Mathf.Min(minWidth, width); maxWidth = Mathf.Max(maxWidth, width);
                minApparent = Mathf.Min(minApparent, width / distance); maxApparent = Mathf.Max(maxApparent, width / distance);
                minHeight = Mathf.Min(minHeight, p.y); maxHeight = Mathf.Max(maxHeight, p.y);
                angles.Add(Mathf.Repeat(Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg, 360));
                for (int i = 0; i < 3; i++)
                    if (island.name.StartsWith("Island_" + (i + 1).ToString("00") + "_")) modelCounts[i]++;
            }
            angles.Sort();
            float minGap = 360, maxGap = 0;
            for (int i = 0; i < angles.Count; i++)
            {
                float next = i + 1 < angles.Count ? angles[i + 1] : angles[0] + 360;
                float gap = next - angles[i];
                minGap = Mathf.Min(minGap, gap); maxGap = Mathf.Max(maxGap, gap);
                Require(gap <= 120, "Islands distributed around viewer");
            }
            Require(maxGap - minGap >= 30, "Irregular spacing after removing the overlapping pair");
            // Removing both smallest islands narrows the size range without resizing survivors.
            Require(maxWidth / minWidth >= 2 && maxApparent / minApparent >= 2, "Physical and visible size variation");
            Require(maxHeight - minHeight >= 15, "Varied elevations");
            foreach (int count in modelCounts) Require(count > 0, "All supplied models represented");
            Require(root.GetComponentsInChildren<Collider>(true).Length == 0, "No colliders");
            var depthShader = Resources.Load<Shader>("SkyIslandDepth");
            Require(depthShader != null && !ShaderUtil.ShaderHasError(depthShader), "Depth shader compiles");
            foreach (var r in renderers) Require(r.sharedMaterial.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"), "Fade shader variant referenced by authored material");
            var source = renderers[0].sharedMaterial;
            var sourceColor = source.GetColor("_BaseColor");
            var sourceQueue = source.renderQueue;
            var sourceSurface = source.GetFloat("_Surface");
            background.SetAscent(0);
            foreach (var r in renderers) Require(!r.enabled, "Hidden in forest");
            var depths = Array.FindAll(root.GetComponentsInChildren<Renderer>(), r => r.sharedMaterial.shader == depthShader);
            Require(depths.Length == renderers.Length, "One depth renderer per island");
            foreach (var r in depths)
            {
                Require(!r.enabled, "No invisible depth in forest");
                Require(r.sharedMaterial.renderQueue > 2980 && r.sharedMaterial.renderQueue < source.renderQueue, "Depth between panorama and colour");
                Require(r.GetComponent<MeshFilter>().sharedMesh == r.transform.parent.GetComponent<MeshFilter>().sharedMesh, "Depth and colour share mesh");
                Require(r.transform.localPosition == Vector3.zero && r.transform.localRotation == Quaternion.identity && r.transform.localScale == Vector3.one, "Matching depth transform");
            }
            background.SetAscent(.5f);
            Require(background.Opacity == 0, "Hidden before sky reveal");
            background.SetAscent(.725f);
            Require(Mathf.Abs(background.Opacity - .5f) < .001f, "Half fade");
            foreach (var r in renderers)
            {
                Require(r.enabled, "Visible during fade");
                Require(r.sharedMaterial.GetFloat("_ZWrite") == 1, "Colour depth remains enabled");
                Require(Mathf.Abs(r.sharedMaterial.GetColor("_BaseColor").a - .5f) < .001f, "Half alpha preserved");
            }
            foreach (var r in depths) Require(r.enabled, "Nearest-surface depth before fade colour");
            var instance = renderers[0].sharedMaterial;
            background.SetAscent(1);
            Require(background.Opacity == 1 && instance.GetColor("_BaseColor").a == 1, "Full reveal");
            foreach (var r in depths) Require(!r.enabled, "Extra depth draw disabled at full reveal");
            background.SetAscent(.8f);
            background.SetAscent(1);
            Require(instance == renderers[0].sharedMaterial, "No repeated material allocation");
            Require(source.GetColor("_BaseColor") == sourceColor && source.renderQueue == sourceQueue && source.GetFloat("_Surface") == sourceSurface, "Shared material unchanged");
            background.SetAscent(0);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) Require(!r.enabled, "Reset hides colour and depth");
            Require(root.GetComponentsInChildren<Renderer>().Length == renderers.Length * 2, "Repeated fades do not add renderers");
            VerifyBobbing(background);
            foreach (var scene in EditorBuildSettings.scenes) Require(!scene.path.Contains("SkyIsland"), "No preview scene in builds");
            Debug.Log("SKY_ISLAND_LAYOUT_PASS: 5 islands, two small islands removed, pointed course-right island lowered 2m, irregular 360 spacing, scale/apparent-size/height variation, safe distance/dome bounds, all 3 models, no colliders, forest/mid/full/reset fade, shared materials, stable instances, no build-scene changes, depth shader/queues/mesh/hidden/reset/fade/full checks");
        }
        finally { DestroyImmediate(root); }
        var window = CreateInstance<SkyIslandLayoutPreview>();
        try
        {
            window.Capture("/private/tmp/sky-islands-layout.png");
            for (int i = 0; i < 4; i++)
            {
                window.yaw = i * 90;
                window.Capture("/private/tmp/sky-islands-" + (i * 90) + ".png");
            }
        }
        finally { window.Cleanup(); DestroyImmediate(window); }
    }

    static void Require(bool success, string description)
    {
        if (!success) throw new InvalidOperationException("SKY_ISLAND_FAIL: " + description);
    }

    static void VerifyBobbing(SkyIslandBackdrop background)
    {
        var root = background.transform;
        var origins = new Vector3[root.childCount];
        var rotations = new Quaternion[root.childCount];
        var scales = new Vector3[root.childCount];
        for (int i = 0; i < root.childCount; i++)
        {
            origins[i] = root.GetChild(i).localPosition;
            rotations[i] = root.GetChild(i).localRotation;
            scales[i] = root.GetChild(i).localScale;
        }
        background.SetAscent(1);
        bool differentPhases = false;
        var minimum = new float[root.childCount];
        var maximum = new float[root.childCount];
        // Sample two minutes: bounded motion in both directions, no positional drift.
        for (int tick = 0; tick <= 1200; tick++)
        {
            background.SetMotionTime(tick * .1f);
            float firstOffset = root.GetChild(0).localPosition.y - origins[0].y;
            for (int i = 0; i < root.childCount; i++)
            {
                var island = root.GetChild(i);
                var delta = island.localPosition - origins[i];
                Require(Mathf.Abs(delta.x) < .0001f && Mathf.Abs(delta.z) < .0001f,
                    "Bobbing preserves horizontal layout");
                Require(Mathf.Abs(delta.y) <= background.bobAmplitude + .0001f, "Bounded bob height");
                Require(island.localRotation == rotations[i] && island.localScale == scales[i],
                    "Bobbing preserves rotation and scale");
                minimum[i] = Mathf.Min(minimum[i], delta.y);
                maximum[i] = Mathf.Max(maximum[i], delta.y);
                differentPhases |= Mathf.Abs(delta.y - firstOffset) > .1f;
            }
        }
        Require(differentPhases, "Independent island rhythms");
        for (int i = 0; i < root.childCount; i++)
            Require(minimum[i] < -.5f && maximum[i] > .5f, "Every island rises and falls");
        background.SetAscent(0);
        for (int i = 0; i < root.childCount; i++)
            Require(root.GetChild(i).localPosition == origins[i], "Hiding restores authored positions");
        background.SetMotionTime(23);
        var sample = root.GetChild(0).localPosition;
        background.SetMotionTime(23);
        Require(root.GetChild(0).localPosition == sample, "Sampling does not accumulate displacement");
        background.SetAscent(0);
        Debug.Log("SKY_ISLAND_BOB_PASS: 5 independent vertical rhythms, two-minute bounds, unchanged XZ/scale/rotation, hide reset, no drift");
    }
}
#endif
