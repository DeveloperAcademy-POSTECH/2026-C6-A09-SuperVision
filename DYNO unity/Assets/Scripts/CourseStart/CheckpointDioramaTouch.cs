#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using SuperVision.ExperimentalClimb;
using SuperVision.MountainMinimap;
using UnityEngine;

namespace SuperVision.CourseStart
{
    // Borrows the existing minimap only. Never changes the course, camera or progress.
    public sealed class CheckpointDioramaTouch : MonoBehaviour
    {
        public enum Stage { Arriving, WaitingForTouch, Returning, Finished }
        public Stage Phase { get; private set; }
        public bool Complete => Phase == Stage.Finished;
        public bool Accepted { get; private set; }
        public Vector3 TouchPoint => map != null ? map.transform.TransformPoint(map.ModelBounds.center) : Vector3.zero;
        public float moveSeconds = 1.3f;
        MountainMapPublisher publisher;
        MountainMapSceneView map;
        Transform handSpace;
        DioramaEntryPresentation presentation;
        DioramaFloatingHum hum;
        Vector3 homePosition, homeScale, centerTarget, returnPosition, returnScale;
        Quaternion homeRotation, facing, returnRotation;
        float age, floatingAge, turnAge, lookAge, repeatRemaining, departureAt;
        bool armed, turning, handNearPreviously, disposed, restored;

        public bool Initialize(MountainMapPublisher maps, Transform inputSpace)
        {
            if (maps == null || maps.IntroActive) return false;
            var head = Camera.main;
            if (head == null) return false;
            map = maps.BeginIntro();
            if (map == null) return false;
            publisher = maps; handSpace = inputSpace;
            homePosition = map.transform.position; homeRotation = map.transform.rotation; homeScale = map.transform.localScale;
            var forward = Vector3.ProjectOnPlane(head.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = Vector3.ProjectOnPlane(inputSpace.forward, Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
            forward.Normalize();
            // Capture the seated facing once. The map does not chase later head movements.
            centerTarget = head.transform.position + forward * DioramaEntrySequence.PresentationDistance
                - Vector3.up * DioramaEntrySequence.EstimatedChestDrop;
            facing = Quaternion.LookRotation(-forward, Vector3.up);
            presentation = gameObject.AddComponent<DioramaEntryPresentation>(); presentation.Initialize(map);
            var sound = new GameObject("Checkpoint diorama hum"); sound.transform.SetParent(transform, false);
            hum = sound.AddComponent<DioramaFloatingHum>(); hum.Initialize(map.transform);
            hum.SetFloating(true);
            Phase = Stage.Arriving;
            return true;
        }
        void Center(float degrees)
        {
            var rotation = facing * Quaternion.Euler(0, degrees, 0);
            var center = map.ModelBounds.center;
            map.transform.localScale = homeScale * 1.30f;
            map.transform.SetPositionAndRotation(centerTarget + Vector3.up * DioramaEntrySequence.FloatingOffset(floatingAge, .012f, 2.8f)
                - rotation * Vector3.Scale(center, map.transform.localScale), rotation);
        }
        public void SuspendInput() { armed = false; handNearPreviously = false; lookAge = 0; }
        public void Step(ClimbHandFrame left, ClimbHandFrame right, double now, float delta)
        {
            if (disposed || restored || map == null || delta <= 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            float elapsed = Mathf.Max(0, delta), dt = Mathf.Min(elapsed, .05f);
            age += dt;
            if (Phase != Stage.Returning) floatingAge += elapsed;
            if (Accepted) floatingAge = Mathf.Min(floatingAge, departureAt);
            if (Phase == Stage.Arriving)
            {
                Center(0);
                var targetPosition = map.transform.position;
                float t = DioramaEntrySequence.Ease(age / Mathf.Max(.1f, moveSeconds));
                map.transform.SetPositionAndRotation(Vector3.Lerp(homePosition, targetPosition, t), Quaternion.Slerp(homeRotation, facing, t));
                map.transform.localScale = Vector3.Lerp(homeScale, homeScale * 1.30f, t);
                if (t >= 1) { Phase = Stage.WaitingForTouch; age = 0; }
                return;
            }
            if (Phase == Stage.WaitingForTouch)
            {
                float distance = Mathf.Min(DioramaEntrySequence.DistanceToModel(left, now, handSpace, map),
                    DioramaEntrySequence.DistanceToModel(right, now, handSpace, map));
                // Require a new approach; a hand already touching during arrival cannot confirm.
                if (float.IsInfinity(distance) || float.IsNaN(distance)) armed = false;
                else if (distance > .05f) armed = true;
                bool near = distance <= .18f;
                var head = Camera.main;
                bool looking = head != null && DioramaEntrySequence.FacingPoint(head.transform.position, head.transform.forward, TouchPoint, 12f);
                lookAge = looking ? lookAge + elapsed : 0;
                if (!turning) repeatRemaining = Mathf.Max(0, repeatRemaining - elapsed);
                if (!Accepted && !turning && ((near && !handNearPreviously) || (looking && lookAge >= .35f && repeatRemaining <= 0)))
                { turning = true; turnAge = 0; }
                handNearPreviously = near;
                if (turning) { turnAge += dt; if (turnAge >= 1.1f) { turning = false; lookAge = 0; repeatRemaining = 1.5f; } }
                Center(turning ? 360 * DioramaEntrySequence.Ease(turnAge / 1.1f) : 0);
                if (!Accepted && armed && distance <= .022f)
                { Accepted = true; departureAt = DioramaEntrySequence.NextFloatingBoundary(floatingAge, 2.8f); }
                presentation.Step(age, elapsed, !Accepted, near);
                if (Accepted && floatingAge >= departureAt)
                {
                    returnPosition = map.transform.position; returnRotation = map.transform.rotation; returnScale = map.transform.localScale;
                    hum.SetFloating(false); presentation.SetWaiting(false);
                    presentation.PlayDepartureSound();
                    Phase = Stage.Returning; age = 0;
                }
                return;
            }
            if (Phase == Stage.Returning)
            {
                presentation.Step(0, elapsed, false, false);
                float t = DioramaEntrySequence.Ease(age / Mathf.Max(.1f, moveSeconds));
                map.transform.SetPositionAndRotation(Vector3.Lerp(returnPosition, homePosition, t), Quaternion.Slerp(returnRotation, homeRotation, t));
                map.transform.localScale = Vector3.Lerp(returnScale, homeScale, t);
                if (t >= 1) { Phase = Stage.Finished; Restore(); }
            }
        }
        void Restore()
        {
            if (restored) return; restored = true;
            presentation?.Dispose(); hum?.Stop();
            if (map != null) { map.transform.SetPositionAndRotation(homePosition, homeRotation); map.transform.localScale = homeScale; }
            publisher?.EndIntro();
        }
        public void Dispose() { if (disposed) return; disposed = true; if (publisher != null) Restore(); }
        void OnDestroy() => Dispose();
    }
}
#endif
