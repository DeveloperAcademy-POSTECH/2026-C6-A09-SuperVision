using UnityEngine;
namespace SuperVision.MountainMinimap {
 public sealed class DioramaMapAsset : MonoBehaviour {
  public Vector3[] route;
  // Uniform samples of original route progress, baked against the actual rock mesh.
  public Vector3[] surfaceRoute;
  public Mesh surfaceRibbon;
  public Vector3[] markerCenters;
  public Quaternion[] markerRotations;
 }
}
