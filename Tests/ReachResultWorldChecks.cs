#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Run in an Editor test project with the production renderer and the numeric Swift fixture.
public static class ReachResultWorldChecks
{
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Debug.Log("RESULT WORLD PASS " + message);
    }
    static void Capture(Transform frame, ReachResultWorldView renderer, ReachResultWorldView.Data data, string output)
    {
        var camera = new GameObject("QA result camera").AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(frame.TransformPoint(new Vector3(0,.28f,-.46f)),
            Quaternion.LookRotation(frame.TransformPoint(new Vector3(0,-.05f,.41f))-frame.TransformPoint(new Vector3(0,.28f,-.46f)), Vector3.up));
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f,.08f,.08f);
        camera.nearClipPlane = .01f; camera.farClipPlane = 10; camera.fieldOfView = 39;
        renderer.Show(data,1,Matrix4x4.identity,camera.transform);
        var rt = new RenderTexture(900,640,24); var prior = RenderTexture.active; camera.targetTexture = rt;
        Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = rt;
        var image = new Texture2D(900,640,TextureFormat.RGBA32,false);
        image.ReadPixels(new Rect(0,0,900,640),0,0); image.Apply();
        File.WriteAllBytes(output,image.EncodeToPNG());
        var pixels = image.GetPixels32();
        Check(pixels.Count(c => c.r>c.g+30 && c.r>c.b+30)>150 &&
              pixels.Count(c => c.g>c.r+18 && c.b>c.r+18)>60 &&
              pixels.Count(c => c.b>c.g+18 && c.r>c.g+5)>60,
              "Unity camera renders all three color-coded paths");
        RenderTexture.active=prior; camera.targetTexture=null;
        UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(camera.gameObject);
    }
    public static void Run()
    {
        try {
            var input = File.ReadAllText(Environment.GetEnvironmentVariable("REACH_RESULT_QA_JSON"));
            var data = JsonUtility.FromJson<ReachResultWorldView.Data>(input);
            var viewer = new GameObject("QA viewer").transform;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            using (var renderer = new ReachResultWorldView(new Material(shader))) {
                // Deliberately rotate and translate the original measurement frame, then move only the viewer.
                var origin = new Vector3(.7f,1.25f,-.4f);
                var yaw = Quaternion.Euler(0,37,0);
                var right = yaw * Vector3.right; var forward = yaw * Vector3.forward;
                data.worldFromMeasurement = new[]{right.x,right.y,-right.z,0, 0f,1,0,0, -forward.x,-forward.y,forward.z,0, origin.x,origin.y,-origin.z,1};
                viewer.position = origin;
                for (int i=0; i<3; i++) {
                    renderer.Show(data, i, Matrix4x4.identity, viewer);
                    var frame = GameObject.Find("Measured palm paths").transform;
                    Check(frame.parent == null && Vector3.Distance(frame.position,origin)<.00001f && Quaternion.Angle(frame.rotation,yaw)<.01f,
                        "unparented original world frame, plane " + i);
                    var lines = frame.GetComponentsInChildren<LineRenderer>().Where(l => l.name.StartsWith("Palm trajectory")).ToArray();
                    Check(lines.Length>=3 && lines.All(l => Mathf.Abs(l.widthMultiplier - (l.name=="Palm trajectory "+i ? .011f : .0045f))<.00001f),
                        "all three paths visible; only selected one emphasized");
                    var startTick = frame.Find("Selected measurement/Start tick").GetComponent<LineRenderer>();
                    var endTick = frame.Find("Selected measurement/End tick").GetComponent<LineRenderer>();
                    var a = (startTick.GetPosition(0)+startTick.GetPosition(1))*.5f;
                    var b = (endTick.GetPosition(0)+endTick.GetPosition(1))*.5f;
                    Check((i==0 ? Mathf.Abs(a.y-b.y) : Mathf.Abs(a.x-b.x))<.00001f && Mathf.Abs(a.z-b.z)<.00001f &&
                        Mathf.Abs(Vector3.Distance(a,b) - new[]{.52f,.38f,.29f}[i])<.001f, "actual horizontal or vertical ruler in metres");
                    Check(frame.Find("Selected measurement/Measurement value/Centimetres").GetComponent<Text>().text == new[]{"52 cm","38 cm","29 cm"}[i],
                        "ruler matches Swift result");
                    var start = frame.Find("Selected measurement/First measuring point");
                    var end = frame.Find("Selected measurement/Second measuring point");
                    Vector3 World(Vector3 p) => origin + yaw * new Vector3(p.x,p.y,-p.z);
                    Check(Vector3.Distance(start.position,World(data.paths[i].firstMark))<.00001f &&
                          Vector3.Distance(end.position,World(data.paths[i].secondMark))<.00001f,"markers at the two recorded coordinates");
                    var old = end.position;
                    viewer.SetPositionAndRotation(origin+new Vector3(.32f,.2f,-.13f),Quaternion.Euler(33,80,14));
                    renderer.Show(data,i,Matrix4x4.identity,viewer);
                    Check(end.position==old && frame.localScale==Vector3.one,"turning or moving head cannot move or rescale paths");
                }
                string image = Environment.GetEnvironmentVariable("REACH_RESULT_QA_IMAGE");
                if (!string.IsNullOrEmpty(image)) Capture(GameObject.Find("Measured palm paths").transform, renderer, data, image);

                var bilateral = new ReachResultWorldView.Data {
                    key = "bilateral-height", worldFromMeasurement = data.worldFromMeasurement,
                    paths = new[] { data.paths[1], data.paths[2] }, isBilateral = true
                };
                renderer.Show(bilateral, 0, Matrix4x4.identity, viewer);
                var handFrame = GameObject.Find("Measured palm paths").transform;
                float furthest = bilateral.paths.SelectMany(path => path.points.Concat(new[] { path.firstMark, path.secondMark })).Max(p => -p.z);
                for (int hand = 0; hand < bilateral.paths.Length; hand++) {
                    var height = handFrame.Find("Hand height " + hand);
                    var path = bilateral.paths[hand];
                    var rail = height.Find("Height ruler").GetComponent<LineRenderer>();
                    var lo = rail.GetPosition(0); var hi = rail.GetPosition(1);
                    var badge = height.Find("Measurement value");
                    Check(lo.z >= furthest + .19f && lo.z == hi.z && hi.z == badge.localPosition.z &&
                          lo.y == path.firstMark.y && hi.y == path.secondMark.y,
                          "both result heights preserve measured Y behind both trails");
                    Check(badge.Find("Centimetres").GetComponent<Text>().text == path.centimeters + " cm",
                          "the spatial height badge displays the Swift centimetres");
                    Check(height.GetComponentsInChildren<LineRenderer>().Any(l => l.name == "Projection"),
                          "dashed guides connect recorded points to the height ruler");
                    var anchor = badge.position;
                    viewer.position += new Vector3(.2f,.1f,0);
                    renderer.Show(bilateral, 1, Matrix4x4.identity, viewer);
                    Check(badge.position == anchor, "head motion and result selection keep the depth anchor fixed");
                }
            }
            Check(GameObject.Find("Measured palm paths")==null,"result geometry clears on departure to game");
            Debug.Log("RESULT WORLD CHECKS PASSED");
            EditorApplication.Exit(0);
        } catch(Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
#endif
