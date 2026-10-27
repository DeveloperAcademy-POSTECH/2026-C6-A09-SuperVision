
using System.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

public class WallPlacement : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform head;

    [Header("Placement")]
    [SerializeField] private float distance = 0.75f;
    [SerializeField] private float heightOffset = -0.12f;

    
    private IEnumerator Start()
    {
        Debug.Log("[WallPlacement] Initializing...");

    #if UNITY_EDITOR
        // Unity 에디터:
        // AR Session의 Tracking 상태를 기다리지 않음
        yield return null;
        yield return null;

        Debug.Log("[WallPlacement] Editor mode");
        PlaceWall();

    #else
        // Vision Pro 실기기:
        // 실제 공간 추적이 시작될 때까지 기다림
        Debug.Log("[WallPlacement] Waiting for tracking...");

        yield return new WaitUntil(() =>
            ARSession.state == ARSessionState.SessionTracking
        );

        // XR 카메라 Transform 안정화를 위해 추가 대기
        for (int i = 0; i < 20; i++)
            yield return new WaitForEndOfFrame();

        Debug.Log("[WallPlacement] Device tracking ready");
        PlaceWall();
    #endif
    }


    public void PlaceWall()
    {
        if (head == null && Camera.main != null)
            head = Camera.main.transform;

        if (head == null)
        {
            Debug.LogError(
                "[WallPlacement] Main Camera not assigned!"
            );
            return;
        }

        // 머리의 수평 방향을 계산
        Vector3 forward = Vector3.ProjectOnPlane(
            head.forward,
            Vector3.up
        );

        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.forward;

        forward.Normalize();

        // 현재 머리 위치를 기준으로 암벽 배치
        transform.position =
            head.position
            + forward * distance
            + Vector3.up * heightOffset;

        transform.rotation =
            Quaternion.LookRotation(forward, Vector3.up);

        Debug.Log(
            $"[WallPlacement] Head: {head.position:F3}, " +
            $"Wall: {transform.position:F3}, " +
            $"AR State: {ARSession.state}"
        );
    }
}
