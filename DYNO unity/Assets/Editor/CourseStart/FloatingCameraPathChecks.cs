using System;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEngine;

public static class FloatingCameraPathChecks
{
    static void Near(float actual, float expected, string label)
    {
        if (Mathf.Abs(actual - expected) > .00001f)
            throw new Exception(label + ": " + actual + " != " + expected);
    }

    public static void Run()
    {
        try
        {
            foreach (bool upper in new[] { false, true })
            {
                var course = new FloatingDemoCourse(mainCourse: true, finalIsland: upper);
                var path = new FloatingCameraPath(course);
                var a = course.Faces[0];
                var b = course.Faces[1];
                float exit = a.PathEnd.y - a.PathStart.y;
                float entry = b.PathStart.y - a.PathStart.y;
                float targetX = b.PathStart.x - a.PathStart.x;
                path.Advance(a.First + a.Count - 1, 0, exit);
                Near(path.X, 0, "First face is vertical");
                path.Advance(b.First + 1, exit, exit);
                Near(path.X, 0, "Grabbing alone cannot move the world");
                float mid = (exit + entry) * .5f;
                path.Advance(b.First + 1, exit, mid);
                Near(path.X, targetX * .5f, "Skipped first hold follows connection");
                path.Advance(b.First + 1, mid, entry);
                Near(path.X, targetX, "Connection reaches next face");
                path.Advance(b.First + b.Count - 1, entry, entry + .10f);
                Near(path.X, targetX, "Face interior stays vertical");
                path.Reset();
                Near(path.X, 0, "Checkpoint clears lateral progress");
                float slope = Mathf.Abs(targetX / (entry - exit));
                foreach (float extra in new[] { 0f, (entry - exit) * .5f, entry - exit - .0001f, entry - exit + .0001f, 1f })
                {
                    path.Reset();
                    path.Advance(a.First + a.Count - 1, 0, exit + extra);
                    path.Advance(b.First + 1, exit + extra, exit + extra + .001f);
                    Near(path.X, Mathf.MoveTowards(0, targetX, .001f * slope), "Over-pull must not steepen the connection");
                }
                path.Reset();
                // The motor can resume above an entry after a vertical jump.
                path.Advance(b.First + 1, entry + 1, entry + 1.01f);
                Near(path.X, Mathf.MoveTowards(0, targetX, .01f * slope), "Post-jump pull is continuous");
                path.Advance(b.First + 1, entry + 1.01f, entry + 2);
                Near(path.X, targetX, "Post-jump pull converges");
                path.Advance(a.First, entry + 2, entry + 2.01f);
                Near(path.X, Mathf.MoveTowards(targetX, 0, .01f * slope), "Earlier face regrab is continuous");
            }
            Debug.Log("FLOATING_CAMERA_PATH_PASS vertical/diagonal/skip/regrab/jump-resume/checkpoint");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
