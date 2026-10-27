using UnityEngine;

public sealed class MeasurementOrigin : MonoBehaviour
{
    public bool IsCaptured { get; private set; }
    public bool Capture(Transform head) {
        if (head == null || !ReachPalmSource.Finite(head.position)) return false;
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (!ReachPalmSource.Finite(forward) || forward.sqrMagnitude < 0.001f) return false;
        transform.SetPositionAndRotation(head.position, Quaternion.LookRotation(forward.normalized, Vector3.up));
        transform.localScale = Vector3.one;
        IsCaptured = true;
        return true;
    }
    // Contract matches ReachMeasure: meters, +X right, +Y up, -Z forward.
    public Vector3 ToMeasurement(Vector3 world) {
        var p = transform.InverseTransformPoint(world);
        return new Vector3(p.x, p.y, -p.z);
    }
    public Vector3 ToWorld(Vector3 measurement) => transform.TransformPoint(new Vector3(measurement.x, measurement.y, -measurement.z));
    public void Clear() { IsCaptured = false; }
}
