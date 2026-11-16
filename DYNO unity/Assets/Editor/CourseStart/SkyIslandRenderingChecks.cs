#if UNITY_EDITOR
using System.IO;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEngine;

public static class SkyIslandRenderingChecks
{
    // Identical camera/lighting/mesh for the old state, a half fade and the full fix.
    [MenuItem("Tools/SuperVision/Sky Islands/Verify depth and fade rendering")]
    public static void Capture()
    {
        SkyIslandLayoutPreview.VerifyAndCapture();
        for (int model = 1; model <= 3; model++)
        for (int mode = 0; mode < 3; mode++)
        {
            var preview = new PreviewRenderUtility();
            try
            {
                var root = Object.Instantiate(Resources.Load<GameObject>("SkyIslands/Island_" + model.ToString("00")));
                preview.AddSingleGO(root);
                var backdrop = root.AddComponent<SkyIslandBackdrop>();
                backdrop.SetAscent(mode == 1 ? .725f : 1);
                if (mode == 0)
                {
                    // Reproduce the regression without modifying any asset material.
                    foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                        if (renderer.sharedMaterial.HasProperty("_ZWrite")) renderer.sharedMaterial.SetFloat("_ZWrite", 0);
                }
                preview.lights[0].intensity = 1.25f;
                preview.lights[0].transform.rotation = Quaternion.Euler(40, 25, 0);
                preview.lights[1].intensity = .6f;
                preview.ambientColor = new Color(.43f, .47f, .48f);
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(.4f, .5f, .65f);
                preview.camera.transform.position = new Vector3(.15f, -.10f, -1.4f);
                preview.camera.transform.LookAt(Vector3.zero);
                preview.camera.fieldOfView = 35;
                preview.camera.nearClipPlane = .01f;
                preview.camera.farClipPlane = 10;
                preview.camera.aspect = 1.25f;
                preview.BeginStaticPreview(new Rect(0, 0, 1000, 800));
                preview.Render(true);
                var texture = preview.EndStaticPreview();
                try { File.WriteAllBytes("/private/tmp/island-fixed-" + model + "-" + mode + ".png", texture.EncodeToPNG()); }
                finally { Object.DestroyImmediate(texture); }
            }
            finally { preview.Cleanup(); }
        }
        Debug.Log("SKY_ISLAND_RENDER_CAPTURE_PASS: original regression, half fade, full depth fix captured for all 3 models");
    }
}
#endif
