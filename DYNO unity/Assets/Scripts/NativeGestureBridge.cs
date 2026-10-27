
using System.Runtime.InteropServices;
using UnityEngine;

public static class NativeGestureBridge
{
    public enum ReachState
    {
        Error = -2,
        NotTracked = -1,
        Outside = 0,
        Holding = 1,
        Completed = 2
    }

#if UNITY_VISIONOS && !UNITY_EDITOR

    [DllImport("__Internal",
        EntryPoint = "RC_Ping")]
    private static extern int NativePing();

    [DllImport("__Internal",
        EntryPoint = "RC_EvaluateReach")]
    private static extern int NativeEvaluateReach(
        float handX, float handY, float handZ,
        float targetX, float targetY, float targetZ,
        float radius, float dwellSeconds,
        float deltaSeconds, int tracked,
        ref float elapsed
    );

#endif

    public static int Ping()
    {
#if UNITY_VISIONOS && !UNITY_EDITOR
        return NativePing();
#else
        // 에디터용 모의 결과
        return 12345;
#endif
    }

    public static ReachState Evaluate(
        Vector3 hand,
        Vector3 target,
        bool tracked,
        float radius,
        float dwellSeconds,
        float deltaSeconds,
        ref float elapsed)
    {
#if UNITY_VISIONOS && !UNITY_EDITOR

        int result = NativeEvaluateReach(
            hand.x, hand.y, hand.z,
            target.x, target.y, target.z,
            radius, dwellSeconds,
            deltaSeconds,
            tracked ? 1 : 0,
            ref elapsed
        );

        return (ReachState)result;

#else
        // Unity 에디터 테스트용 C# 구현
        // 실제 Vision Pro 빌드는 위 Swift 함수를 사용

        if (!tracked)
        {
            elapsed = 0f;
            return ReachState.NotTracked;
        }

        float distanceSquared =
            (hand - target).sqrMagnitude;

        float r = Mathf.Max(0f, radius);

        if (distanceSquared > r * r)
        {
            elapsed = 0f;
            return ReachState.Outside;
        }

        elapsed += Mathf.Clamp(
            deltaSeconds, 0f, 0.05f
        );

        return elapsed >= Mathf.Max(0.01f, dwellSeconds)
            ? ReachState.Completed
            : ReachState.Holding;
#endif
    }
}
