using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;

public class SwiftUIWindowProbe : MonoBehaviour
{
#if UNITY_VISIONOS && !UNITY_EDITOR
    [DllImport("__Internal",
        EntryPoint = "RC_OpenRehabSettings")]
    private static extern void OpenNativeWindow();
#endif

    private IEnumerator Start()
    {
        // Unity 초기화 후 Window 열기 요청
        yield return new WaitForSecondsRealtime(2f);

#if UNITY_VISIONOS && !UNITY_EDITOR
        Debug.Log("[WindowProbe] Requesting SwiftUI window");

        OpenNativeWindow();
#else
        Debug.Log("[WindowProbe] Editor mode");
#endif
    }
}
