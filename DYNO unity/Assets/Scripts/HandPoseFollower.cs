
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

public class HandPoseFollower : MonoBehaviour
{
    public enum TrackingPoint { SingleJoint = 0, PalmMidpoint = 1 }
    [SerializeField] private TrackingPoint trackingPoint = TrackingPoint.SingleJoint;
    [SerializeField] private bool showPalmMarkers = true;
    [SerializeField] private Material palmMarkerMaterial;
    private GameObject markerRoot;
    private Transform wristMarker, knuckleMarker, palmMarker;
    private readonly List<Material> markerMaterials = new List<Material>();
    private double lastJointsUpdate = double.NegativeInfinity;
    [SerializeField] private bool useRightHand = true;
    [SerializeField] private XRHandJointID jointId =
        XRHandJointID.IndexTip;

    [SerializeField] private float editorMoveSpeed = 0.4f;

    public bool IsTracked { get; private set; }
    public bool UsesRightHand => useRightHand;

    private XRHandSubsystem handSubsystem;
    private Renderer handRenderer;

    private readonly List<XRHandSubsystem> subsystems =
        new List<XRHandSubsystem>();

    [SerializeField] private bool logTrackingChanges = true;
    private string lastTrackingStatus;

    private void Awake()
    {
        handRenderer = GetComponent<Renderer>();
    }

    private void Start()
    {
#if UNITY_EDITOR
        if (Camera.main != null)
        {
            transform.position =
                Camera.main.transform.position +
                Camera.main.transform.forward * 0.48f -
                Vector3.up * 0.12f;
        }
#endif
    }

    /// <summary>
    /// Changes the tracked hand for the climbing course. Tracking is reset for
    /// one frame so the previous hand pose cannot complete a newly selected
    /// left/right hold.
    /// </summary>
    public void SelectHand(bool selectRightHand)
    {
        if (useRightHand == selectRightHand)
            return;

        useRightHand = selectRightHand;
        lastTrackingStatus = null;
        SetTracking(false);
    }

    private void Update()
    {
#if UNITY_EDITOR
        UpdateEditorHand();
#else
        UpdateDeviceHand();
#endif
    }

    private void UpdateDeviceHand()
    {
        if (handSubsystem == null || !handSubsystem.running)
        {
            subsystems.Clear();
            SubsystemManager.GetSubsystems(subsystems);

            ReleaseSubsystem();

            foreach (var subsystem in subsystems)
            {
                if (subsystem.running)
                {
                    handSubsystem = subsystem;
                    handSubsystem.updatedHands += OnHandsUpdated;
                    break;
                }
            }
        }

        if (handSubsystem == null)
        {
            SetTracking(false);
            LogStatus("Subsystem not running");
            return;
        }

        XRHand hand = useRightHand
            ? handSubsystem.rightHand
            : handSubsystem.leftHand;

        if (!hand.isTracked)
        {
            SetTracking(false);
            LogStatus("Hand not tracked");
            return;
        }

        if (trackingPoint == TrackingPoint.PalmMidpoint)
        {
            if (Time.realtimeSinceStartupAsDouble - lastJointsUpdate >= 0.25 ||
                !hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out Pose wrist) ||
                !hand.GetJoint(XRHandJointID.MiddleProximal).TryGetPose(out Pose knuckle) ||
                !ReachPalmSource.Finite(wrist.position) || !ReachPalmSource.Finite(knuckle.position))
            {
                SetTracking(false);
                LogStatus("Palm unavailable: fresh wrist and middle knuckle required");
                return;
            }
            transform.localPosition = (wrist.position + knuckle.position) * 0.5f;
            // This is wrist orientation, not an inferred palm orientation.
            transform.localRotation = wrist.rotation;
            SetTracking(true);
            var space = transform.parent;
            ShowMarkers(space != null ? space.TransformPoint(wrist.position) : wrist.position,
                space != null ? space.TransformPoint(knuckle.position) : knuckle.position);
            LogStatus("Palm midpoint tracked");
            return;
        }
        if (markerRoot != null) markerRoot.SetActive(false);
        XRHandJoint joint = hand.GetJoint(jointId);

        if (!joint.TryGetPose(out Pose pose))
        {
            SetTracking(false);
            LogStatus("Joint pose unavailable");
            return;
        }

        // Camera Offset의 자식이라는 전제
        transform.localPosition = pose.position;
        transform.localRotation = pose.rotation;

        SetTracking(true);
        LogStatus("Tracking OK");
    }

    private void SetTracking(bool tracked)
    {
        IsTracked = tracked;

        if (handRenderer != null)
            handRenderer.enabled = tracked && !(trackingPoint == TrackingPoint.PalmMidpoint && showPalmMarkers);
        if (markerRoot != null)
            markerRoot.SetActive(tracked && trackingPoint == TrackingPoint.PalmMidpoint && showPalmMarkers);
    }

    private void LogStatus(string status)
    {
        if (!logTrackingChanges || status == lastTrackingStatus)
            return;

        lastTrackingStatus = status;

        var point = trackingPoint == TrackingPoint.PalmMidpoint ? "Wrist/MiddleProximal midpoint" : jointId.ToString();
        Debug.Log(
            $"[HandFollower] {status}, " +
            $"Point={point}, " +
            $"WorldPos={transform.position:F3}"
        );
    }

    private void UpdateEditorHand()
    {
        Keyboard keyboard = Keyboard.current;
        bool tracked = trackingPoint != TrackingPoint.PalmMidpoint || keyboard == null || !keyboard.tKey.isPressed;
        SetTracking(tracked);
        if (trackingPoint == TrackingPoint.SingleJoint && markerRoot != null) markerRoot.SetActive(false);

        if (keyboard == null)
        {
            if (trackingPoint == TrackingPoint.PalmMidpoint && tracked)
                ShowMarkers(transform.position - Vector3.up * 0.04f, transform.position + Vector3.up * 0.04f);
            return;
        }

        Vector3 move = Vector3.zero;

        if (keyboard.aKey.isPressed) move.x -= 1f;
        if (keyboard.dKey.isPressed) move.x += 1f;

        if (keyboard.qKey.isPressed) move.y -= 1f;
        if (keyboard.eKey.isPressed) move.y += 1f;

        if (keyboard.wKey.isPressed) move.z += 1f;
        if (keyboard.sKey.isPressed) move.z -= 1f;

        transform.position +=
            move.normalized *
            editorMoveSpeed *
            Time.deltaTime;
        if (trackingPoint == TrackingPoint.PalmMidpoint && tracked)
            ShowMarkers(transform.position - Vector3.up * 0.04f, transform.position + Vector3.up * 0.04f);
    }

    public void SelectHand(bool right)
    {
        useRightHand = right;
        lastJointsUpdate = double.NegativeInfinity;
        SetTracking(false);
    }

    private void OnHandsUpdated(XRHandSubsystem subsystem, XRHandSubsystem.UpdateSuccessFlags flags, XRHandSubsystem.UpdateType type)
    {
        if (type != XRHandSubsystem.UpdateType.Dynamic) return;
        var required = useRightHand ? XRHandSubsystem.UpdateSuccessFlags.RightHandJoints : XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints;
        lastJointsUpdate = (flags & required) != 0 ? Time.realtimeSinceStartupAsDouble : double.NegativeInfinity;
        if (trackingPoint == TrackingPoint.PalmMidpoint && (flags & required) == 0) SetTracking(false);
    }

    private void ShowMarkers(Vector3 wristWorld, Vector3 knuckleWorld)
    {
        if (!showPalmMarkers) return;
        if (markerRoot == null)
        {
            var shader = palmMarkerMaterial != null ? palmMarkerMaterial.shader :
                Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (shader == null)
            {
                Debug.LogError("Assign MeasurementPreviewUnlit to Palm Marker Material to display markers.", this);
                showPalmMarkers = false;
                SetTracking(IsTracked);
                return;
            }
            markerRoot = new GameObject(name + " Palm markers");
            // Independent unit-scale root: the existing hand sphere may have a small scale.
            if (gameObject.scene.name == "DontDestroyOnLoad") DontDestroyOnLoad(markerRoot);
            else UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(markerRoot, gameObject.scene);
            wristMarker = CreateMarker("Wrist (blue)", Color.cyan, 0.015f, shader);
            knuckleMarker = CreateMarker("Middle knuckle (yellow)", Color.yellow, 0.015f, shader);
            palmMarker = CreateMarker("Midpoint (green)", Color.green, 0.022f, shader);
        }
        wristMarker.position = wristWorld;
        knuckleMarker.position = knuckleWorld;
        palmMarker.position = (wristWorld + knuckleWorld) * 0.5f;
        markerRoot.SetActive(IsTracked);
    }

    private Transform CreateMarker(string title, Color color, float size, Shader shader)
    {
        var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dot.name = title;
        dot.transform.SetParent(markerRoot.transform, false);
        dot.transform.localScale = Vector3.one * size;
        var collider = dot.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        var material = palmMarkerMaterial != null ? new Material(palmMarkerMaterial) : new Material(shader);
        material.color = color;
        markerMaterials.Add(material);
        dot.GetComponent<Renderer>().sharedMaterial = material;
        return dot.transform;
    }

    private void ReleaseSubsystem()
    {
        if (handSubsystem != null) handSubsystem.updatedHands -= OnHandsUpdated;
        handSubsystem = null;
        lastJointsUpdate = double.NegativeInfinity;
    }
    private void OnDisable() { ReleaseSubsystem(); SetTracking(false); }
    private void OnDestroy()
    {
        ReleaseSubsystem();
        if (markerRoot != null) Destroy(markerRoot);
        foreach (var material in markerMaterials) Destroy(material);
    }
}
