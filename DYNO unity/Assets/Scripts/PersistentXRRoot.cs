using UnityEngine;

/// <summary>
/// Attach to first scene's root AR Session, XR Origin, XR Interaction Manager.
/// The existing Unity XR / AR providers then survive content Scene loads.
/// Do not put an additional active XR rig in the following content scenes.
/// </summary>
[DefaultExecutionOrder(-1000)]
public sealed class PersistentXRRoot : MonoBehaviour
{
    private void Awake()
    {
        if (transform.parent != null)
        {
            Debug.LogError(
                $"[XRPersist] {name} must be a Scene root object.", this);
            return;
        }

        DontDestroyOnLoad(gameObject);
        Debug.Log($"[XRPersist] Preserving {name} across Scene loads", this);
    }
}
