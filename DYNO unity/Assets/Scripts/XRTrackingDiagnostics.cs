
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.ARFoundation;

public class XRTrackingDiagnostics : MonoBehaviour
{
    [SerializeField] private Transform xrOrigin;
    [SerializeField] private Transform handTarget;

    private readonly List<XRHandSubsystem> subsystems =
        new List<XRHandSubsystem>();

    private float nextLogTime;

    private void Update()
    {
        // 로그가 너무 많이 출력되지 않도록 2초 간격
        if (Time.unscaledTime < nextLogTime)
            return;

        nextLogTime = Time.unscaledTime + 2f;

        subsystems.Clear();
        SubsystemManager.GetSubsystems(subsystems);

        XRHandSubsystem active = null;

        foreach (var subsystem in subsystems)
        {
            if (subsystem.running)
            {
                active = subsystem;
                break;
            }
        }

        string cameraPosition = Camera.main != null
            ? Camera.main.transform.position.ToString("F3")
            : "Camera not found";

        Debug.Log(
            $"[XRDiag] AR State: {ARSession.state}, " +
            $"HandSubsystems: {subsystems.Count}, " +
            $"Running: {active != null}, " +
            $"Camera: {cameraPosition}"
        );

        if (active == null)
            return;

        XRHand rightHand = active.rightHand;

        bool hasPalmPose = rightHand
            .GetJoint(XRHandJointID.Palm)
            .TryGetPose(out Pose palmPose);

        Debug.Log(
            $"[XRDiag] Right tracked: {rightHand.isTracked}, " +
            $"Palm valid: {hasPalmPose}, " +
            $"Palm position: {palmPose.position:F3}"
        );

        if (hasPalmPose && xrOrigin != null)
        {
            Vector3 worldPalm =
                xrOrigin.TransformPoint(palmPose.position);

            Debug.Log(
                $"[XRDiag] World palm: {worldPalm:F3}, " +
                $"Target: " +
                (handTarget != null
                    ? handTarget.position.ToString("F3")
                    : "Not assigned")
            );
        }
    }
}
