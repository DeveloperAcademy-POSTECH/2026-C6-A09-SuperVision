using System;
using System.Collections;
using System.Reflection;
using SuperVision.CourseStart;
using UnityEngine;

public static class MockCourseChecks
{
    public static void Run()
    {
        var obj = new GameObject("test");
        try
        {
            var controller = obj.AddComponent<MockCourseStart>();
            var iterator = (IEnumerator)typeof(MockCourseStart).GetMethod("Prepare", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(controller, null);
            Check(iterator.MoveNext() && controller.CurrentPhase == MockCourseStart.Phase.Preparing, "prepare");
            Check(iterator.MoveNext() && controller.CurrentPhase == MockCourseStart.Phase.Countdown && controller.Countdown == 3, "ready before countdown");
            Check(controller.HoldCount == 5, "generated holds");
            var hold = GameObject.Find("Mock hold 1").GetComponent<MockHold>();
            controller.Touch(hold); Check(controller.Touched == 0, "countdown blocks interaction");
            Check(iterator.MoveNext() && controller.Countdown == 2, "countdown 2");
            Check(iterator.MoveNext() && controller.Countdown == 1, "countdown 1");
            Check(!iterator.MoveNext() && controller.CurrentPhase == MockCourseStart.Phase.Playing, "playing");
            controller.Touch(hold); controller.Touch(hold); Check(controller.Touched == 1, "single touch");
            Debug.Log("MOCK_COURSE_CHECKS_PASSED");
        }
        finally { var course = GameObject.Find("MOCK course"); if (course != null) UnityEngine.Object.DestroyImmediate(course); UnityEngine.Object.DestroyImmediate(obj); }
    }
    static void Check(bool condition, string name) { if (!condition) throw new Exception("Mock course check failed: " + name); }
}
