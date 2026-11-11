#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
#if UNITY_VISIONOS && !UNITY_EDITOR
using Unity.XR.CoreUtils;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#endif

namespace SuperVision.CourseStart
{
    /// <summary>
    /// Finds the real, tracked floor before a course is committed. The chosen height is
    /// sampled once by CoursePlacementGate; it never follows the user during a climb.
    /// </summary>
    [DefaultExecutionOrder(-9990)]
    public sealed class CourseFloorTracker : MonoBehaviour
    {
#if UNITY_VISIONOS && !UNITY_EDITOR
        ARPlaneManager planes;

        void Awake()
        {
            ConfigurePlanes();
        }

        void Update()
        {
            // The measurement bridge can temporarily disable the shared manager when its
            // own measurement control is off. A direct game entry still needs floor data.
            ConfigurePlanes();
        }

        void ConfigurePlanes()
        {
            if (CourseRuntimePlatform.IsSimulator) return;
            if (planes == null) planes = GetComponent<ARPlaneManager>() ?? gameObject.AddComponent<ARPlaneManager>();
            planes.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.NotAxisAligned;
            if (!planes.enabled) planes.enabled = true;
        }

        public static bool TryGetFloor(Transform head, out float floorY)
        {
            floorY = 0;
            if (CourseRuntimePlatform.IsSimulator) return false;
            if (head == null) return false;
            var origin = head.GetComponentInParent<XROrigin>();
            var root = origin != null ? origin.gameObject : head.root.gameObject;
            var tracker = root.GetComponent<CourseFloorTracker>() ?? root.AddComponent<CourseFloorTracker>();
            tracker.ConfigurePlanes();
            if (tracker.planes == null || !tracker.planes.enabled) return false;

            ARPlane classifiedFloor = null;
            float classifiedDistance = float.PositiveInfinity;
            foreach (var plane in tracker.planes.trackables)
            {
                if (plane == null || plane.trackingState != TrackingState.Tracking || plane.subsumedBy != null) continue;
                if (Vector3.Dot(plane.transform.up, Vector3.up) < .96f) continue;
                float belowHead = head.position.y - plane.transform.position.y;
                // A floor must be meaningfully below the viewer. This rejects near-head
                // surfaces even if their semantic classification arrives incorrectly.
                if (belowHead < .5f || belowHead > 2f) continue;

                if ((plane.classifications & PlaneClassifications.Floor) != 0)
                {
                    if (belowHead < classifiedDistance) { classifiedDistance = belowHead; classifiedFloor = plane; }
                }
            }

            // Do not promote an unclassified horizontal surface to a floor. At a desk that
            // surface can be the tabletop, and committing it would permanently place the
            // climbing course at table height. The placement gate waits for Floor before
            // using its separately announced eye-height fallback after the timeout.
            if (classifiedFloor == null) return false;
            floorY = classifiedFloor.transform.position.y;
            return !float.IsNaN(floorY) && !float.IsInfinity(floorY);
        }
#else
        public static bool TryGetFloor(Transform head, out float floorY)
        {
            floorY = 0;
            return false;
        }
#endif
    }
}
#endif
