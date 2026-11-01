#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using System.Collections.Generic;
using System;
using SuperVision.Climbing;
namespace SuperVision.CourseStart
{
    // Experimental adapter: fixture positions are registered with the teammate-owned hold course.
    public sealed class PlaceholderCourseView : MonoBehaviour
    {
        public Material material;
        public GameObject holdPrefab;
        SwiftReachCourse holdCourse;
        readonly List<GameObject> spawnedHolds = new List<GameObject>();
        public SwiftReachCourse HoldCourse => holdCourse;
        GameObject content;
        readonly List<(Material material, Color color)> colors = new List<(Material, Color)>();
        Camera camera;
        CameraClearFlags previousFlags;
        Color previousBackground;
        public float RevealProgress { get; private set; }
        public bool IsPrepared => content != null;
        public void Prepare()
        {
            Clear();
            camera = Camera.main;
            if (camera != null) {
                previousFlags = camera.clearFlags; previousBackground = camera.backgroundColor;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            }
            content = new GameObject("Development placeholder course");
            content.transform.SetParent(transform, false);
            Add(PrimitiveType.Cube, new Vector3(0, 0, 2), new Vector3(2, 2, .05f), Color.gray);
            if (holdPrefab == null) throw new InvalidOperationException("Hold_Base prefab missing");
            // The measurement preview intentionally removes the game's follower.
            // Supply an isolated runtime follower for this experimental course.
            var hand = new GameObject("Experimental hand tracker");
            hand.transform.SetParent(content.transform, false);
            hand.AddComponent<HandPoseFollower>();
            holdCourse = content.AddComponent<SwiftReachCourse>();
            holdCourse.PauseEvaluation = true;
            for (int i = 0; i < 5; i++) {
                var position = new Vector3(-.6f + .3f * i, -.2f + .4f * (i % 2), 1.9f);
                var requiredHand = i % 2 == 0 ? HoldHand.Right : HoldHand.Left;
                var hold = HoldRuntimeSpawner.SpawnAndRegister(holdCourse, holdPrefab, content.transform,
                    position, Quaternion.identity, Vector3.one, $"Fixture_{i + 1:00}", requiredHand);
                if (hold == null) throw new InvalidOperationException("Failed to register fixture hold " + i);
                spawnedHolds.Add(hold.gameObject); hold.gameObject.SetActive(false);
            }
            content.AddComponent<HoldCourseFeedbackBinder>();
            SetReveal(0);
            if (Camera.main != null)
            {
                var head = Camera.main.transform;
                var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (forward.sqrMagnitude > .01f) content.transform.SetPositionAndRotation(head.position, Quaternion.LookRotation(forward));
            }
        }
        void Add(PrimitiveType type, Vector3 position, Vector3 scale, Color color)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.transform.SetParent(content.transform, false);
            obj.transform.localPosition = position; obj.transform.localScale = scale;
            var renderer = obj.GetComponent<Renderer>();
            if (material != null) renderer.material = material;
            colors.Add((renderer.material, color));
            renderer.material.color = Color.black;
        }
        // Fade the game from black after the system has opened the full space.
        public void SetReveal(float value)
        {
            RevealProgress = Mathf.Clamp01(value);
            foreach (var item in colors) if (item.material != null) item.material.color = Color.Lerp(Color.black, item.color, RevealProgress);
            foreach (var hold in spawnedHolds) if (hold != null && hold.activeSelf != (RevealProgress >= 1f)) hold.SetActive(RevealProgress >= 1f);
        }
        public void SetPaused(bool paused) { if (holdCourse != null) holdCourse.PauseEvaluation = paused; }
        public void Clear()
        {
            if (content == null) return;
            if (camera != null) { camera.clearFlags = previousFlags; camera.backgroundColor = previousBackground; camera = null; }
            foreach (var item in colors) if (item.material != null) Destroy(item.material);
            colors.Clear(); spawnedHolds.Clear(); if (holdCourse != null) { holdCourse.enabled = false; holdCourse = null; } RevealProgress = 0;
            Destroy(content); content = null;
        }
        void OnDestroy() { Clear(); }
    }
}
#endif
