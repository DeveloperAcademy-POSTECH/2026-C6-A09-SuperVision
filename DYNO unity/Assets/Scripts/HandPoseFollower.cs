
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

public class HandPoseFollower : MonoBehaviour
{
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

            handSubsystem = null;

            foreach (var subsystem in subsystems)
            {
                if (subsystem.running)
                {
                    handSubsystem = subsystem;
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
            handRenderer.enabled = tracked;
    }

    private void LogStatus(string status)
    {
        if (!logTrackingChanges || status == lastTrackingStatus)
            return;

        lastTrackingStatus = status;

        Debug.Log(
            $"[HandFollower] {status}, " +
            $"Joint={jointId}, " +
            $"WorldPos={transform.position:F3}"
        );
    }

    private void UpdateEditorHand()
    {
        SetTracking(true);

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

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
    }
}
