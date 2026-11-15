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
    void OnDisable() => Cleanup();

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
            Require(root.transform.childCount == 7 && renderers.Length == 7, "Seven islands");
            var rightIsland = root.transform.Find("Island_02_07");
            Require(rightIsland != null && Vector3.Distance(rightIsland.localPosition, new Vector3(50, 6, 0)) < .001f,
                "Additional island fills course-right at 90 degrees without following the head");
            Require(Vector3.Distance(rightIsland.localScale, Vector3.one * 12) < .001f, "Right island width 12m");
            string[] sizeNames = { "Island_01_01", "Island_03_02", "Island_02_03", "Island_01_04", "Island_02_05", "Island_03_06", "Island_02_07" };
            float[] sizeWidths = { 4.5f, 10.5f, 8.25f, 18f, 3.75f, 16f, 12f };
            for (int i = 0; i < sizeNames.Length; i++)
            {
                var island = root.transform.Find(sizeNames[i]);
                Require(island != null && Vector3.Distance(island.localScale, Vector3.one * sizeWidths[i]) < .001f,
                    "Requested scale, preserving front-left island: " + sizeNames[i]);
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
            Require(minGap <= 30 && maxGap >= 70, "Clustered and open sectors instead of equal spacing");
            // Keeping the largest front-left island unchanged while enlarging all others
            // reduces the intended apparent-size ratio from 8.12 to approximately 5.42.
            Require(maxWidth / minWidth >= 4 && maxApparent / minApparent >= 5.4f, "Strong physical and visible size variation");
            Require(maxHeight - minHeight >= 20, "Varied elevations");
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
            foreach (var scene in EditorBuildSettings.scenes) Require(!scene.path.Contains("SkyIsland"), "No preview scene in builds");
            Debug.Log("SKY_ISLAND_LAYOUT_PASS: 7 islands, additional course-right island, irregular 360 spacing, scale/apparent-size/height variation, safe distance/dome bounds, all 3 models, no colliders, forest/mid/full/reset fade, shared materials, stable instances, no build-scene changes, depth shader/queues/mesh/hidden/reset/fade/full checks");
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
}
#endif
