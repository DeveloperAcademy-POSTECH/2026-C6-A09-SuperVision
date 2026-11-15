#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;
using UnityEngine.XR.VisionOS;
using UnityEngine.XR.VisionOS.InputDevices;
using SuperVision.ExperimentalClimb;
using SuperVision.VirtualGloves;

namespace SuperVision.CourseStart
{
    // Shares Unity's hand provider. Does not create an ARKit session or a native window.
    [DefaultExecutionOrder(110)]
    public sealed class WristPauseHUD : MonoBehaviour
    {
        public DevelopmentCourseController owner;
        public bool previewInEditor;
        readonly List<XRHandSubsystem> systems = new List<XRHandSubsystem>();
        readonly Vector3[] wrists = new Vector3[2];
        readonly Vector3[] fingerDirections = new Vector3[2];
        readonly Vector3[] palmNormals = new Vector3[2];
        readonly bool[] poses = new bool[2];
        readonly double[] observed = { double.NegativeInfinity, double.NegativeInfinity };
        XRHandSubsystem hands;
        double lastSample, candidateSince, lastValid;
        int selected = -1, candidate = -1;
        RectTransform panel;
        Text timer;
        readonly RawImage[] digits = new RawImage[5];
        Texture2D fontAtlas;
        Material digitMaterial;
        double nextFontAttempt;
        int displayedSeconds = -1;
        Material material;
        bool nativePreview, autoTest, autoLeft, autoRight;
        float replayTime;
        double resumeAt;
        int replayStage = -1;
        GameObject dummyWrist;
        Material dummyMaterial;
        static readonly XRHandJointID[] TouchTips = { XRHandJointID.ThumbTip, XRHandJointID.IndexTip,
            XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip };
        readonly DirectTouchState[] directTouches = new DirectTouchState[5];
        float proximity;
        const float EdgePadding = 18, IconWidth = 16, ContentGap = 10, DividerWidth = 1;
        const float MaxTimerWidth = 4 * 14 + 8; // 00:00, matching DigitAdvance.
        const float Width = 2 * EdgePadding + IconWidth + 2 * ContentGap + DividerWidth + MaxTimerWidth;
        const float Height = 50, Scale = .00056f; // 7.672 x 2.8 cm
        const float TextCenter = Width / 2 - EdgePadding - MaxTimerWidth / 2;
        const float IconCenter = -Width / 2 + EdgePadding + IconWidth / 2;
        const float DividerCenter = IconCenter + IconWidth / 2 + ContentGap + DividerWidth / 2;
        const float InkBrightness = 4; // White HDR ink compensates the forest's neutral tonemapping.
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_WristHUDPreview();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_WristCopyFontAtlas([System.Runtime.InteropServices.Out] byte[] output, int capacity);
#endif
        bool Preview => nativePreview || (Application.isEditor && previewInEditor);
        void Start()
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            int mode = RC_WristHUDPreview();
            nativePreview = mode != 0;
            autoTest = mode == 2;
#endif
        }
        // Engineering tolerances, to tune on-device. Normal points out of the palm.
        public static bool WatchPose(Vector3 wrist, Vector3 forward, Vector3 palm, Transform head, int hand, bool retaining)
        {
            Vector3 toHead = head.position - wrist;
            float distance = toHead.magnitude;
            if (distance < .18f || distance > .85f || forward.sqrMagnitude < .0001f || palm.sqrMagnitude < .0001f) return false;
            return Vector3.Dot(palm.normalized, toHead.normalized) > (retaining ? .25f : .45f)
                && Vector3.Dot(forward.normalized, head.right * (hand == 0 ? 1 : -1)) > (retaining ? .25f : .45f)
                && Vector3.Dot(-toHead.normalized, head.forward) > .45f;
        }
        void Capture(XRHandSubsystem source, XRHandSubsystem.UpdateSuccessFlags flags, XRHandSubsystem.UpdateType type)
        {
            if (Preview) return;
            if (type != XRHandSubsystem.UpdateType.Dynamic || Camera.main == null) return;
            lastSample = Time.realtimeSinceStartupAsDouble;
            var head = Camera.main.transform;
            var origin = head.parent;
            for (int h = 0; h < 2; h++) {
                poses[h] = false;
                var hand = h == 0 ? source.leftHand : source.rightHand;
                var required = h == 0 ? XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints : XRHandSubsystem.UpdateSuccessFlags.RightHandJoints;
                if ((flags & required) == 0 || !hand.isTracked ||
                    !hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var w) ||
                    !hand.GetJoint(XRHandJointID.MiddleProximal).TryGetPose(out var m) ||
                    !hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var i) ||
                    !hand.GetJoint(XRHandJointID.LittleProximal).TryGetPose(out var l)) continue;
                Vector3 World(Vector3 p) => origin != null ? origin.TransformPoint(p) : p;
                SubmitJoints(h, World(w.position), World(m.position), World(i.position), World(l.position), head, lastSample);
            }
        }
        // Both real and synthetic joint samples use this anatomical normal and pose gate.
        public static bool WatchJoints(int hand, Vector3 wrist, Vector3 middle, Vector3 index, Vector3 little, Transform head, bool retaining)
        {
            Vector3 forward = middle - wrist;
            // Cross product has units of square metres, unlike a direction vector.
            // A normal 8 cm by 5 cm hand produces length .004, squared .000016.
            // Reject only degenerate geometry, then normalize before direction gating.
            Vector3 palm = HandPalm(hand, forward, index - little);
            if (palm.sqrMagnitude < 1e-10f) return false;
            return WatchPose(wrist, forward, palm.normalized, head, hand, retaining);
        }
        void SubmitJoints(int hand, Vector3 wrist, Vector3 middle, Vector3 index, Vector3 little, Transform head, double now)
        {
            wrists[hand] = wrist; observed[hand] = now;
            poses[hand] = WatchJoints(hand, wrist, middle, index, little, head, selected == hand);
            if (poses[hand]) {
                fingerDirections[hand] = (middle - wrist).normalized;
                palmNormals[hand] = HandPalm(hand, middle - wrist, index - little).normalized;
            }
        }
        // Unity coordinates: index-minus-little points toward the thumb.
        static Vector3 HandPalm(int hand, Vector3 forward, Vector3 towardThumb) =>
            Vector3.Cross(towardThumb, forward) * (hand == 0 ? 1 : -1);
        // Canvas front faces -Z. Align its reading axis with the hand, mirrored for
        // right/left anatomy. Limit obliqueness without replacing wrist roll with head roll.
        public static Quaternion WristRotation(Vector3 fingers, Vector3 palm, Vector3 viewerAway, int hand)
        {
            Vector3 normal = Vector3.RotateTowards(viewerAway.normalized, -palm.normalized, 50 * Mathf.Deg2Rad, 0).normalized;
            Vector3 right = Vector3.ProjectOnPlane(fingers * (hand == 0 ? 1 : -1), normal).normalized;
            return Quaternion.LookRotation(normal, Vector3.Cross(normal, right).normalized);
        }
        void Replay(Transform head, double now)
        {
            replayTime += Time.unscaledDeltaTime;
            float t = replayTime % 16;
            int stage = t < 5 ? 0 : t < 7 ? 1 : t < 8 ? 2 : t < 13 ? 3 : 4;
            if (stage != replayStage) {
                replayStage = stage;
                Debug.Log("[WristHUD Replay] " + new[] { "LEFT palm facing viewer", "LEFT back facing viewer: expect hidden", "tracking lost: expect hidden", "RIGHT palm facing viewer", "tracking lost: expect hidden" }[stage]);
            }
            poses[0] = poses[1] = false;
            if (stage == 2 || stage == 4) { if (dummyWrist != null) dummyWrist.SetActive(false); return; }
            int h = stage == 3 ? 1 : 0;
            Vector3 wrist = head.TransformPoint(new Vector3((h == 0 ? -.18f : .18f) + .04f * Mathf.Sin(t), -.21f + .025f * Mathf.Sin(t * 1.5f), .55f));
            Quaternion rotation = Quaternion.AngleAxis(25 * Mathf.Sin(t * .9f), head.forward)
                * Quaternion.AngleAxis(20 * Mathf.Sin(t * .7f), head.right);
            Vector3 forward = rotation * head.right * (h == 0 ? 1 : -1);
            // With palms facing the viewer and fingers pointing inward,
            // the thumb-side knuckles are above the little-finger knuckles.
            Vector3 across = rotation * head.up * (stage == 1 ? -1 : 1);
            SubmitJoints(h, wrist, wrist + forward * .08f, wrist + forward * .075f + across * .025f,
                wrist + forward * .075f - across * .025f, head, now);
            if (dummyWrist == null) {
                dummyWrist = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dummyWrist.name = "TEST synthetic wrist joint"; Destroy(dummyWrist.GetComponent<Collider>());
                dummyWrist.transform.localScale = Vector3.one * .025f;
                dummyMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                dummyMaterial.SetColor("_BaseColor", Color.cyan); dummyWrist.GetComponent<Renderer>().sharedMaterial = dummyMaterial;
            }
            dummyWrist.SetActive(true); dummyWrist.transform.position = wrist;
        }
        // Run after VirtualGlovePresenter.LateUpdate so placement reads the final rig.
        void LateUpdate()
        {
            var camera = Camera.main;
            if (camera == null || owner == null) { Hide(); return; }
            double now = Time.realtimeSinceStartupAsDouble;
            if (!Preview && (hands == null || !hands.running || now - lastSample > .5)) {
                Detach(); systems.Clear(); SubsystemManager.GetSubsystems(systems);
                foreach (var system in systems) if (system.running) { hands = system; hands.updatedHands += Capture; lastSample = now; break; }
            }
            if (Preview && autoTest && resumeAt > 0 && now >= resumeAt && !owner.SystemSuspended) {
                owner.HandleCommand(3); resumeAt = 0;
                Debug.Log("[WristHUD Replay] Resume command, phase=" + owner.CurrentPhase);
            }
            bool replayAllowed = Preview && owner.EnvironmentPresented && (owner.CurrentPhase == DevelopmentCourseController.Phase.Dissolving || owner.CurrentPhase == DevelopmentCourseController.Phase.Playing);
            if (owner.SystemSuspended || (owner.CurrentPhase != DevelopmentCourseController.Phase.Playing && !replayAllowed)) {
                Hide(); if (dummyWrist != null) dummyWrist.SetActive(false); return;
            }
            if (Preview) Replay(camera.transform, now);
            bool fresh0 = poses[0] && now - observed[0] < .15;
            bool fresh1 = poses[1] && now - observed[1] < .15;
            int previousHand = selected;
            int next = selected == 0 && fresh0 ? 0 : selected == 1 && fresh1 ? 1 : fresh0 ? 0 : fresh1 ? 1 : -1;
            if (next != candidate) { candidate = next; candidateSince = now; }
            if (next >= 0) {
                lastValid = now;
                if (selected < 0 && now - candidateSince < .15) return;
                selected = next;
            } else if (selected < 0 || now - lastValid > .35) { Hide(); return; }
            EnsureView();
            if (panel == null) return;
            bool wasVisible = panel.gameObject.activeSelf;
            panel.gameObject.SetActive(true);
            var head = camera.transform;
            // Freeze both position and rotation throughout the brief tracking/pose grace period.
            if (next >= 0) {
                Vector3 wrist = wrists[selected], fingers = fingerDirections[selected], palm = palmNormals[selected];
                var gloves = owner.courseView != null ? owner.courseView.Gloves : null;
                // Gate with real sensor poses, but anchor to the actual amplified/retargeted
                // glove. Never jump back to the physical wrist if that glove is hidden.
                if (!Preview && gloves != null && !TryGetRenderedFrame(gloves, selected, out wrist, out fingers, out palm)) {
                    Hide(); return;
                }
                Vector3 target = WristPosition(wrist, fingers, palm, selected);
                // Re-evaluate the facing bound from the final panel location, not just the wrist.
                Quaternion orientation = WristRotation(fingers, palm, target - head.position, selected);
                bool smooth = wasVisible && previousHand == selected;
                panel.position = smooth ? Vector3.Lerp(panel.position, target, 1 - Mathf.Exp(-18 * Time.unscaledDeltaTime)) : target;
                panel.rotation = smooth ? Quaternion.Slerp(panel.rotation, orientation, 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime)) : orientation;
            }
            float remaining = owner.RemainingSeconds;
            float duration = owner.courseView != null && owner.courseView.Demo != DemoTerrain.None ? 300 : 180;
            material.SetFloat("_Progress", Mathf.Clamp01(remaining / duration));
            int seconds = Mathf.CeilToInt(Mathf.Max(0, remaining));
            UpdateDigits(seconds);
            if (!wasVisible || previousHand != selected) ResetDirectTouch();
            // Additional input path: an actual finger of the opposite rendered glove.
            // Do not accept touches during the pose/tracking grace period.
            float proximityTarget = 0;
            if (!Preview && next >= 0 && TryDirectTouch(now, out proximityTarget)) { Activate(); return; }
            if (next < 0) ResetDirectTouch();
            proximity = Mathf.Lerp(proximity, proximityTarget, 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime));
            material.SetFloat("_Proximity", proximity);
            if (autoTest && ((replayTime >= 3 && replayStage == 0 && !autoLeft) || (replayTime >= 11 && replayStage == 3 && !autoRight))) {
                if (selected == 0) autoLeft = true; else autoRight = true;
                // Deliberately miss first, then select the moving capsule with a synthetic gaze/pinch ray.
                bool miss = Hits(new Ray(head.position, -head.forward));
                bool hit = Hits(new Ray(head.position, panel.position - head.position));
                Debug.Log("[WristHUD Replay] synthetic selection on " + (selected == 0 ? "LEFT" : "RIGHT") + " HUD (no selecting-hand filter), miss=" + miss + " hit=" + hit);
                if (!miss && hit) { Activate(); resumeAt = now + 2; }
                else Debug.LogError("[WristHUD Replay] Ray acceptance failed");
                return;
            }
            // The OS supplies gaze only at gesture start. No head-direction substitute for selection.
            foreach (var device in InputSystem.devices) if (device is VisionOSSpatialPointerDevice pointer) {
                foreach (var input in pointer.inputs) {
                    var state = input.ReadValue();
                    if (state.phase != VisionOSSpatialPointerPhase.Began) continue;
                    var origin = head.parent;
                    Vector3 start = origin != null ? origin.TransformPoint(state.startRayOrigin) : state.startRayOrigin;
                    Vector3 direction = origin != null ? origin.TransformDirection(state.startRayDirection) : state.startRayDirection;
                    if (Hits(new Ray(start, direction))) { Activate(); return; }
                }
            }
#if UNITY_EDITOR
            if (Preview && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Hits(camera.ScreenPointToRay(Mouse.current.position.ReadValue()))) Activate();
#endif
        }
        bool Hits(Ray ray)
        {
            if (ray.direction.sqrMagnitude < .5f || !new Plane(panel.forward, panel.position).Raycast(ray, out float t) || t < 0) return false;
            Vector3 p = panel.InverseTransformPoint(ray.GetPoint(t));
            float x = Mathf.Max(Mathf.Abs(p.x) - (Width - Height) / 2, 0);
            return x * x + p.y * p.y <= (Height / 2 + 8) * (Height / 2 + 8);
        }
        bool TryDirectTouch(double now, out float proximityTarget)
        {
            proximityTarget = 0;
            var gloves = owner.courseView != null ? owner.courseView.Gloves : null;
            if (gloves == null) { ResetDirectTouch(); return false; }
            int touchingHand = 1 - selected;
            for (int i = 0; i < TouchTips.Length; i++) {
                if (!gloves.TryGetRenderedJoint(touchingHand, TouchTips[i], out var tip)) {
                    directTouches[i] = default; continue;
                }
                proximityTarget = Mathf.Max(proximityTarget, TouchProximity(tip.position, panel.position, panel.rotation));
                if (directTouches[i].Step(tip.position, panel.position, panel.rotation, now)) return true;
            }
            return false;
        }
        void ResetDirectTouch()
        {
            System.Array.Clear(directTouches, 0, directTouches.Length);
            proximity = 0;
            if (material != null) material.SetFloat("_Proximity", 0);
        }
        // Contact guidance only, not gaze hover. Fade in within 6 cm of the front,
        // with a 12 mm lateral feather around the rounded fingertip contact region.
        public static float TouchProximity(Vector3 tip, Vector3 center, Quaternion rotation)
        {
            Vector3 p = Quaternion.Inverse(rotation) * (tip - center);
            if (p.z > 0) return 0;
            float x = Mathf.Max(Mathf.Abs(p.x) - (Width - Height) * Scale * .5f, 0);
            float outside = Mathf.Max(0, Mathf.Sqrt(x * x + p.y * p.y) - (Height * Scale * .5f + .004f));
            float lateral = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(outside / .012f));
            float approach = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((-p.z - .006f) / .054f));
            return lateral * approach;
        }

        // World-space swept fingertip test against the current displayed capsule.
        // Canvas front is -Z. Require a fresh approach from >=18 mm in front, then
        // crossing the 6 mm fingertip contact plane. No dwell/pinch required.
        public struct DirectTouchState
        {
            Vector3 previous;
            double previousTime;
            bool sampled, armed;
            public bool Step(Vector3 tip, Vector3 center, Quaternion rotation, double now)
            {
                var delta = tip - previous;
                bool continuous = sampled && now > previousTime && now - previousTime <= .1 && delta.sqrMagnitude <= .15f * .15f;
                Vector3 from = Quaternion.Inverse(rotation) * (previous - center);
                Vector3 to = Quaternion.Inverse(rotation) * (tip - center);
                previous = tip; previousTime = now; sampled = true;
                if (!continuous) { armed = false; return false; }
                // Use the current panel transform for BOTH samples. A moving HUD
                // cannot click itself by sweeping over a stationary fingertip.
                if (from.z <= -.018f) armed = true;
                if (armed && from.z < -.006f && to.z >= -.006f) {
                    armed = false;
                    float t = (-.006f - from.z) / (to.z - from.z);
                    Vector3 contact = Vector3.Lerp(from, to, t);
                    float x = Mathf.Max(Mathf.Abs(contact.x) - (Width - Height) * Scale * .5f, 0);
                    float radius = Height * Scale * .5f + .004f;
                    return x * x + contact.y * contact.y <= radius * radius;
                }
                if (to.z > .02f) armed = false;
                return false;
            }
        }
        // Place beside the wrist on the thumb side, slightly toward the forearm.
        // Anatomical axes keep this offset correct when either wrist rolls; the
        // display's readability tilt clamp must not move the anchor onto the hand.
        public static Vector3 WristPosition(Vector3 wrist, Vector3 fingers, Vector3 palm, int hand)
        {
            Vector3 forward = fingers.normalized;
            Vector3 thumb = Vector3.Cross(forward, palm).normalized * (hand == 0 ? 1 : -1);
            return wrist - forward * .04f + thumb * .065f + palm.normalized * .015f;
        }
        public static bool TryGetRenderedFrame(VirtualGlovePresenter gloves, int hand,
            out Vector3 wrist, out Vector3 fingers, out Vector3 palm)
        {
            wrist = fingers = palm = Vector3.zero;
            if (gloves == null || !gloves.TryGetRenderedJoint(hand, XRHandJointID.Wrist, out var w) ||
                !gloves.TryGetRenderedJoint(hand, XRHandJointID.MiddleProximal, out var m) ||
                !gloves.TryGetRenderedJoint(hand, XRHandJointID.IndexProximal, out var i) ||
                !gloves.TryGetRenderedJoint(hand, XRHandJointID.LittleProximal, out var l)) return false;
            wrist = w.position;
            fingers = m.position - wrist;
            palm = HandPalm(hand, fingers, i.position - l.position);
            if (fingers.sqrMagnitude < .000001f || palm.sqrMagnitude < 1e-10f) return false;
            fingers.Normalize(); palm.Normalize();
            return true;
        }
        // Keep digits evenly spaced, but give the narrow colon its own advance.
        public static float DigitAdvance(char glyph) => glyph == ':' ? 8 : 14;
        void UpdateDigits(int seconds)
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (fontAtlas == null && Time.realtimeSinceStartupAsDouble >= nextFontAttempt) {
                nextFontAttempt = Time.realtimeSinceStartupAsDouble + .5;
                int size = -RC_WristCopyFontAtlas(null, 0);
                if (size > 0 && size < 2 * 1024 * 1024) {
                    var bytes = new byte[size];
                    if (RC_WristCopyFontAtlas(bytes, size) == size) {
                        var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                        if (ImageConversion.LoadImage(atlas, bytes, false)) {
                            atlas.wrapMode = TextureWrapMode.Clamp; atlas.filterMode = FilterMode.Trilinear; atlas.anisoLevel = 4;
                            atlas.Apply(true, true); fontAtlas = atlas;
                            foreach (var digit in digits) digit.texture = fontAtlas;
                            timer.gameObject.SetActive(false); displayedSeconds = -1;
                        } else Destroy(atlas);
                    }
                }
            }
#endif
            seconds = Mathf.Clamp(seconds, 0, 5999);
            if (seconds == displayedSeconds) return;
            displayedSeconds = seconds;
            string value = seconds / 60 + ":" + (seconds % 60).ToString("00");
            if (fontAtlas == null) { timer.text = value; return; }
            float textWidth = 0;
            foreach (char glyph in value) textWidth += DigitAdvance(glyph);
            float cursor = TextCenter - textWidth * .5f;
            for (int i = 0; i < digits.Length; i++) {
                digits[i].gameObject.SetActive(i < value.Length);
                if (i >= value.Length) continue;
                int glyph = value[i] == ':' ? 10 : value[i] - '0';
                digits[i].uvRect = new Rect(glyph / 16f, 0, 1f / 16, 1);
                float advance = DigitAdvance(value[i]);
                digits[i].rectTransform.anchoredPosition = new Vector2(cursor + advance * .5f, 0);
                cursor += advance;
            }
        }
        void Activate()
        {
            owner.HandleCommand(4);
            if (Preview) {
                if (owner.CurrentPhase == DevelopmentCourseController.Phase.Paused) Debug.Log("[WristHUD Replay] PASS real controller paused; native menu requested");
                else Debug.LogError("[WristHUD Replay] FAIL pause phase=" + owner.CurrentPhase);
            }
            Hide();
        }
        void EnsureView()
        {
            if (panel != null) return;
            var shader = Resources.Load<Shader>("WristHUD");
            if (shader == null) { Debug.LogError("Missing WristHUD shader"); return; }
            material = new Material(shader);
            material.SetVector("_Size", new Vector4(Width, Height, 0, 0));
            material.SetVector("_Layout", new Vector4(IconCenter, DividerCenter, 0, 0));
            material.SetFloat("_InkBrightness", InkBrightness);
            var root = new GameObject("Wrist pause capsule", typeof(RectTransform), typeof(Canvas), typeof(RawImage));
            panel = (RectTransform)root.transform;
            panel.sizeDelta = new Vector2(Width, Height); panel.localScale = Vector3.one * Scale;
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var image = root.GetComponent<RawImage>(); image.material = material; image.raycastTarget = false;
            var label = new GameObject("Remaining time", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(panel, false);
            timer = label.GetComponent<Text>(); timer.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // High-resolution fallback is used in Editor and briefly while native atlas loads.
            timer.fontSize = 128; timer.alignment = TextAnchor.MiddleCenter; timer.color = Color.white; timer.raycastTarget = false;
            timer.rectTransform.sizeDelta = new Vector2(480, 224); timer.rectTransform.localScale = Vector3.one * .25f;
            timer.rectTransform.anchoredPosition = new Vector2(TextCenter, 0);
            // Only the atlas alpha supplies glyph coverage. Background tint and
            // lighting never tint the white foreground; preserve antialiased edges.
            digitMaterial = new Material(Resources.Load<Shader>("WristHUDInk"));
            digitMaterial.SetFloat("_InkBrightness", InkBrightness);
            timer.material = digitMaterial;
            for (int i = 0; i < digits.Length; i++) {
                var digit = new GameObject("System font digit " + i, typeof(RectTransform), typeof(RawImage));
                digit.transform.SetParent(panel, false);
                digits[i] = digit.GetComponent<RawImage>(); digits[i].material = digitMaterial;
                digits[i].color = Color.white; digits[i].raycastTarget = false; digits[i].rectTransform.sizeDelta = new Vector2(18, 36);
                digit.SetActive(false);
            }
            root.SetActive(false);
        }
        void Hide() { if (panel != null) panel.gameObject.SetActive(false); selected = candidate = -1; ResetDirectTouch(); }
        void Detach() { if (hands != null) hands.updatedHands -= Capture; hands = null; poses[0] = poses[1] = false; }
        void OnDisable() { Detach(); Hide(); if (dummyWrist != null) dummyWrist.SetActive(false); }
        void OnDestroy() { Detach(); if (panel != null) Destroy(panel.gameObject); if (material != null) Destroy(material); if (dummyWrist != null) Destroy(dummyWrist); if (dummyMaterial != null) Destroy(dummyMaterial); if (fontAtlas != null) Destroy(fontAtlas); if (digitMaterial != null) Destroy(digitMaterial); }
    }
}
#endif
