using System;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEngine;

public static class FloatingCameraPathChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        try
        {
            bool corrected = false;
            foreach (bool upper in new[] { false, true })
            {
                var course = new FloatingDemoCourse(mainCourse: true, finalIsland: upper);
                var path = new FloatingCameraPath(course);
                path.Advance(0, 0, .5f);
                Check(path.X == 0, "Free zone must allow vertical-only ascent");
                for (int f = 1; f < course.Faces.Count; f++)
                {
                    var a = course.Faces[f - 1];
                    var b = course.Faces[f];
                    var middle = path.Sample(f, (a.PathEnd.y + b.PathStart.y) * .5f);
                    Check(Mathf.Abs(middle.HalfWidth - FloatingCameraPath.ConnectionHalfWidth) < .00001f,
                        "Connection must have a wider corridor");
                    var entry = path.Sample(f, b.PathStart.y);
                    Check(entry.HalfWidth == FloatingCameraPath.FaceHalfWidth, "Width must return smoothly at face entry");
                    foreach (float extra in new[] { 0f, .1f, .5f, 1f })
                    {
                        path.Reset();
                        float height = b.PathStart.y - course.Faces[0].PathStart.y + extra;
                        int hold = b.First + b.Count - 1;
                        path.Advance(hold, height, height);
                        Check(path.X == 0, "Acquisition or a paused sample must not move");
                        path.Advance(hold, height, height + .01f);
                        Check(Mathf.Abs(path.X) <= .00012f, "Initial correction must ramp in");
                        for (int i = 0; i < 100; i++)
                        {
                            float before = path.X;
                            float y = height + .01f + i * .01f;
                            path.Advance(hold, y, y + .01f);
                            Check(Mathf.Abs(path.X - before) <= .002501f, "Lateral speed exceeded ascent limit");
                        }
                        corrected |= Mathf.Abs(path.X) > .001f;
                        float stopped = path.X;
                        path.Advance(hold, height, height);
                        Check(path.X == stopped, "No ascent must freeze correction");
                        path.Reset();
                        Check(path.X == 0 && path.ActiveFace == 0, "Checkpoint must clear correction");
                        var split = new FloatingCameraPath(course);
                        path.Advance(hold, height, height + .2f);
                        for (int i = 0; i < 20; i++)
                            split.Advance(hold, height + i * .01f, height + (i + 1) * .01f);
                        Check(Mathf.Abs(path.X - split.X) < .00002f, "Sample segmentation changed correction");
                    }
                }
            }
            Check(corrected, "No edge correction was exercised");
            Debug.Log("FLOATING_CORRIDOR_PASS free ascent/widening/ramp/overpull/skip/ascent cap/pause/reset/sample rate");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
