#if UNITY_EDITOR
using System;
// Keep the established verification entry point on the current game path.
// The legacy float-endpoint planner remains covered by PersonalizedCourseChecks.
public static class PersonalizedPlayChecks {
    public static void Run() {
        Environment.SetEnvironmentVariable("DYNO_PERSONALIZED","1");
        Environment.SetEnvironmentVariable("DYNO_PERSONALIZED_EXAMPLE","1");
        GeneratedCoursePlayChecks.Run();
    }
}
#endif
