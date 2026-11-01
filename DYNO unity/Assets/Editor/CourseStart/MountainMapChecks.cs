using System;
using SuperVision.MountainMinimap;
using UnityEngine;
public static class MountainMapChecks
{
    public static void Verify()
    {
        var map = MountainMapGeometry.Create();
        Check(map.triangles.Length % 3 == 0 && map.vertices.Length > 10, "triangular terrain");
        foreach (var i in map.triangles) Check(i >= 0 && i < map.vertices.Length, "valid mesh index");
        for (int i = 0; i < map.triangles.Length; i += 3)
            Check(Vector3.Cross(map.vertices[map.triangles[i+1]] - map.vertices[map.triangles[i]],
                map.vertices[map.triangles[i+2]] - map.vertices[map.triangles[i]]).sqrMagnitude > .00001f, "nondegenerate face");
        var copy = JsonUtility.FromJson<MountainMapGeometry>(JsonUtility.ToJson(map));
        Check(copy.route.Length == map.route.Length && copy.vertices.Length == map.vertices.Length, "bridge geometry JSON round trip");
        Check(Vector3.Distance(copy.PointAt(0), map.route[0]) < .00001f, "start position");
        Check(Vector3.Distance(copy.PointAt(1), map.route[map.route.Length-1]) < .00001f, "summit position");
        float previous = -1;
        for (int i = 0; i <= 100; i++) {
            var point = map.PointAt(i/100f);
            Check(point.y >= previous - .0001f, "route never descends"); previous = point.y;
        }
        Check(new MountainMapProgress(3, 6).fraction == .5f, "accepted height / goal");
        Check(new MountainMapProgress(-1, 6).fraction == 0 && new MountainMapProgress(9, 6).fraction == 1, "progress bounds");
        foreach (var value in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            Check(!new MountainMapProgress(1, value).valid, "unknown goal is not a percentage");
        Check(!new MountainMapProgress(float.NaN, 6).valid, "invalid height rejected");
        Debug.Log("MOUNTAIN_MAP_CHECKS_PASSED geometry/progress/serialization/route");
    }
    static void Check(bool ok, string reason) { if (!ok) throw new Exception("Mountain minimap: " + reason); }
}
