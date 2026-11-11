#if UNITY_EDITOR
using System;
using System.Reflection;
using SuperVision.Climbing;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ChalkProjectionChecks
{
    delegate bool Project(Vector3 target, out Vector3 point, out Vector3 normal);
    public static void Run()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Chalk camera").AddComponent<Camera>(); camera.tag = "MainCamera";
        camera.transform.position = new Vector3(0, 0, -5);
        var root = new GameObject("Hold projection fixture");
        var feedback = root.AddComponent<HoldFeedbackController>();
        var project = (Project)Delegate.CreateDelegate(typeof(Project), feedback,
            typeof(HoldFeedbackController).GetMethod("TryProjectToHoldSurface", BindingFlags.NonPublic | BindingFlags.Instance));
        var box = root.AddComponent<BoxCollider>();
        var unrelated = GameObject.CreatePrimitive(PrimitiveType.Cube); unrelated.transform.position = new Vector3(0, 0, -3);
        var child = new GameObject("Dynamic model child"); child.transform.SetParent(root.transform, false);
        var sphere = child.AddComponent<SphereCollider>(); child.transform.localPosition = new Vector3(0, 0, -1);
        bool sync = Physics.autoSyncTransforms, backfaces = Physics.queriesHitBackfaces;
        int cases = 0;
        void Compare(string name, Vector3 target)
        {
            bool actual = project(target, out var point, out var normal);
            bool expected = Reference(root.transform, target, out var oldPoint, out var oldNormal);
            if (actual != expected || (actual && (Vector3.Distance(point, oldPoint) > .00001f || Vector3.Distance(normal, oldNormal) > .00001f)))
                throw new Exception($"Chalk projection changed: {name} actual={actual} {point}/{normal} reference={expected} {oldPoint}/{oldNormal}");
            cases++;
        }
        try
        {
            Physics.autoSyncTransforms = true;
            Compare("nearest own child, foreign occluder", Vector3.zero);
            sphere.isTrigger = true; Compare("ignore trigger", Vector3.zero);
            sphere.isTrigger = false; sphere.enabled = false; Compare("ignore disabled", Vector3.zero);
            sphere.enabled = true; child.SetActive(false); Compare("ignore inactive", Vector3.zero);
            child.SetActive(true); root.transform.SetPositionAndRotation(new Vector3(.2f, .1f, .3f), Quaternion.Euler(10, 22, 3));
            Compare("moved before automatic sync", root.transform.position);
            root.transform.localScale = new Vector3(1.2f, .8f, 1.1f); Compare("nonuniform scale", root.transform.position);
            camera.transform.position = root.transform.position; Compare("origin inside", root.transform.position + Vector3.forward);
            camera.transform.position = new Vector3(0, 0, -5);
            child.transform.SetParent(null, true); Compare("model removed", root.transform.position);
            child.transform.SetParent(root.transform, false); child.transform.localPosition = Vector3.back;
            Compare("model replaced", root.transform.position);
            var nested = new GameObject("Nested collider added after previous stamp"); nested.transform.SetParent(child.transform, false);
            nested.AddComponent<CapsuleCollider>(); Compare("new nested collider", root.transform.position);
            sphere.enabled = false; nested.SetActive(false);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); root.transform.localScale = Vector3.one;
            var tie = root.AddComponent<BoxCollider>(); Compare("equal-distance surfaces", Vector3.zero);
            UnityEngine.Object.DestroyImmediate(tie);
            Physics.autoSyncTransforms = false; Physics.SyncTransforms();
            root.transform.position = new Vector3(0, 0, 1); Compare("manual-sync mode before sync", root.transform.position);
            Physics.SyncTransforms(); Compare("manual-sync mode after sync", root.transform.position);
            var meshObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = meshObject.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(meshObject);
            box.enabled = false; var meshCollider = root.AddComponent<MeshCollider>(); meshCollider.sharedMesh = mesh;
            foreach (bool convex in new[] { false, true })
            foreach (bool backface in new[] { false, true })
            {
                meshCollider.convex = convex; Physics.queriesHitBackfaces = backface; Physics.SyncTransforms();
                Compare("mesh convex=" + convex + " backfaces=" + backface, root.transform.position);
            }
            camera.tag = "Untagged"; Compare("no camera fallback", root.transform.position); camera.tag = "MainCamera";
            meshCollider.enabled = false; Compare("no collider fallback", root.transform.position);
            box.enabled = true; Physics.SyncTransforms();
            for (int i = 0; i < 16; i++) project(root.transform.position, out _, out _);
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++) project(root.transform.position, out _, out _);
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            if (bytes != 0) throw new Exception("Warm chalk projection allocated " + bytes + " bytes");
            Debug.Log($"CHALK_PROJECTION_CHECKS_PASSED cases={cases} warmAllocBytes={bytes} grab-code-unchanged");
        }
        finally
        {
            Physics.autoSyncTransforms = sync; Physics.queriesHitBackfaces = backfaces;
            UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(unrelated); UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }

    static bool Reference(Transform root, Vector3 target, out Vector3 point, out Vector3 normal)
    {
        var camera = Camera.main;
        var origin = camera != null ? camera.transform.position : target + root.forward * 2;
        var direction = target - origin; float distance = direction.magnitude;
        point = Vector3.zero; normal = Vector3.forward;
        if (distance < .0001f) return false;
        float closest = float.PositiveInfinity;
        foreach (var hit in Physics.RaycastAll(origin, direction / distance, distance + 2, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider == null || !(hit.collider.transform == root || hit.collider.transform.IsChildOf(root)) || hit.distance >= closest) continue;
            closest = hit.distance; point = hit.point; normal = hit.normal;
        }
        return closest < float.PositiveInfinity;
    }
}
#endif
