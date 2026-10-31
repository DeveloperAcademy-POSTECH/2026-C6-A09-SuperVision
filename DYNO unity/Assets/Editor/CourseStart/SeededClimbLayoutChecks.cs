using System;
using UnityEngine;
using SuperVision.ExperimentalClimb;

public static class SeededClimbLayoutChecks
{
    static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); }

    public static void Verify()
    {
        var settings = new ClimbLayoutSettings();
        for (int seed = 0; seed < 100; seed++)
        {
            var layout = new SeededClimbLayout(seed, settings);
            var repeat = new SeededClimbLayout(seed, settings);
            Check(layout.Count == 32, "Two starting holds plus thirty climbing holds; no ledge");
            Check(layout[0].position == new Vector3(-.17f, -.25f, .50f) &&
                layout[1].position == new Vector3(.17f, -.25f, .50f), "Initial head-relative placement");
            Check(layout.Bounds.size.z > .1f, "Course must actually vary in depth");
            for (int i = 0; i < layout.Count; i++)
            {
                Vector3 p = layout[i].position;
                Check(p == repeat[i].position, "Same seed must reproduce every coordinate");
                Check(Mathf.Abs(p.x) <= .5756f && p.z >= .35f && p.z <= .65001f, "Lateral and depth bounds");
                Check(layout[i].rotation == Quaternion.identity, "Current holds retain teammate-facing orientation");
                if (i >= 2)
                {
                    float rise = p.y - layout[i - 1].position.y;
                    Check(rise >= .13999f && rise <= .22001f, "Connected rise stays 14–22cm");
                }
                for (int j = 0; j < i; j++)
                    Check(Vector3.Distance(p, layout[j].position) >= .12999f, "Minimum 3D separation");
            }
            Check(Mathf.Abs(layout[31].position.y - layout.GoalHeight - settings.startHeight) < .00001f,
                "Final hold reaches starting row at goal, including different course lengths");
        }
        Check(new SeededClimbLayout(10)[2].position != new SeededClimbLayout(11)[2].position, "Different seeds change course");
        var shortSettings = new ClimbLayoutSettings { steps = 4, startHeight = -.4f, depth = .6f };
        var shortLayout = new SeededClimbLayout(10, shortSettings);
        Check(shortLayout.Count == 6 && shortLayout.GoalHeight < 1, "Goal follows configured course length");
        shortSettings.startHeight = -2;
        Check(shortLayout[0].position.y == -.4f, "Layout is a snapshot independent of later settings edits");
        foreach (var invalid in new[] { new ClimbLayoutSettings { steps = 0 },
            new ClimbLayoutSettings { depth = float.NaN }, new ClimbLayoutSettings { depthJitter = .5f } })
        {
            bool rejected = false;
            try { new SeededClimbLayout(0, invalid); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "Invalid layout must be rejected");
        }
        Debug.Log("SEEDED_CLIMB_LAYOUT_CHECKS_PASSED seeds=100");
    }
}
