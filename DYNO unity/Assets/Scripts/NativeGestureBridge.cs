
using System.Runtime.InteropServices;

public static class NativeGestureBridge
{
#if UNITY_VISIONOS && !UNITY_EDITOR

    [DllImport("__Internal",
        EntryPoint = "RC_Ping")]
    private static extern int NativePing();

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

}
