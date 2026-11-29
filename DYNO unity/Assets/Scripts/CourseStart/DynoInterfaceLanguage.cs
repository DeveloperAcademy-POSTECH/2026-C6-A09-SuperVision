using System;
using System.Threading.Tasks;
using UnityEngine;

namespace SuperVision.CourseStart
{
    public static class DynoInterfaceLanguage
    {
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int RC_DynoInterfaceUsesEnglish();
#endif
        [ThreadStatic] static bool? workerUsesEnglish;

        public static bool IsEnglish
        {
            get
            {
                if (workerUsesEnglish.HasValue) return workerUsesEnglish.Value;
#if UNITY_VISIONOS && !UNITY_EDITOR
                return RC_DynoInterfaceUsesEnglish() != 0;
#else
                return PlayerPrefs.GetString("DYNO.InterfaceLanguage", "ko") == "en";
#endif
            }
        }

        // Start on the main thread, where the active UI preference can be read.
        public static Task<T> RunInBackground<T>(Func<T> work)
        {
            bool usesEnglish = IsEnglish;
            return Task.Run(() =>
            {
                var previous = workerUsesEnglish;
                workerUsesEnglish = usesEnglish;
                try { return work(); }
                finally { workerUsesEnglish = previous; }
            });
        }

        public static string Text(string korean, string english) => IsEnglish ? english : korean;

        public static Texture2D CourseHint(string name)
        {
            var english = IsEnglish ? Resources.Load<Texture2D>("CourseHints/en/" + name) : null;
            return english != null ? english : Resources.Load<Texture2D>("CourseHints/" + name);
        }
    }
}
