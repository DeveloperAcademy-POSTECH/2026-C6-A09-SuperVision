#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperVision.CourseStart
{
    // Owns the async operation independently of the course view: Unity scene loads
    // cannot be cancelled, so even a destroyed view must finish and unload its request.
    public sealed class ForestEnvironmentLoad : MonoBehaviour
    {
        static ForestEnvironmentLoad current;
        AsyncOperation operation;
        bool activate, cancelled;
        string sceneName;
        CourseEntryTiming timing;
        public Scene Scene { get; private set; }
        public bool IsStaged => operation != null && operation.progress >= .9f;
        public bool IsReady => !cancelled && operation != null && operation.isDone && Scene.IsValid() && Scene.isLoaded;

        public static ForestEnvironmentLoad Begin(string sceneName, CourseEntryTiming timing)
        {
            var host = new GameObject("Forest loading lifetime");
            DontDestroyOnLoad(host);
            var request = host.AddComponent<ForestEnvironmentLoad>();
            request.sceneName = sceneName;
            request.timing = timing;
            request.StartCoroutine(request.Run());
            return request;
        }

        public void Activate() => activate = true;

        public void Cancel()
        {
            if (cancelled) return;
            cancelled = true;
            // A staged load blocks Unity's async queue. Drain it before unloading;
            // never leave activation disabled on a cancelled request.
            if (operation != null) operation.allowSceneActivation = true;
            Hide(Scene);
        }

        static void Hide(Scene scene)
        {
            if (scene.IsValid() && scene.isLoaded)
                foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != sceneName) return;
            Scene = scene;
            // sceneLoaded runs before Start/rendering. Restore forest lighting and
            // hide a cancelled activation immediately, even before the coroutine resumes.
            if (cancelled) Hide(scene);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (operation != null) operation.allowSceneActivation = true;
        }

        IEnumerator Run()
        {
            // Serialize retirement and re-entry so an old request cannot unload a
            // newer scene with the same name (including rapid cancel/restart).
            while (current != null && !cancelled) yield return null;
            if (cancelled) { Destroy(gameObject); yield break; }
            current = this;
            var existing = SceneManager.GetSceneByName(sceneName);
            if (existing.IsValid() && existing.isLoaded)
            {
                Hide(existing);
                yield return SceneManager.UnloadSceneAsync(existing);
            }
            if (!cancelled && Application.CanStreamedLevelBeLoaded(sceneName))
            {
                timing?.Mark("forest-load-start");
                SceneManager.sceneLoaded += OnSceneLoaded;
                operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
                operation.allowSceneActivation = false;
                while (!cancelled && operation.progress < .9f) yield return null;
                if (!cancelled) timing?.Mark("forest-data-ready");
                while (!cancelled && !activate) yield return null;
                if (!cancelled) timing?.Mark("forest-activation-start");
                operation.allowSceneActivation = true;
                yield return operation;
                SceneManager.sceneLoaded -= OnSceneLoaded;
                if (!cancelled) timing?.Mark("forest-activated");
                while (!cancelled) yield return null;
                Hide(Scene);
                if (Scene.IsValid() && Scene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(Scene);
            }
            else if (!cancelled) Debug.LogError($"Forest environment scene '{sceneName}' is not in the build settings.");
            current = null;
            Destroy(gameObject);
        }
    }

    public sealed class CourseEntryTiming
    {
        static int nextID;
        readonly int id = ++nextID;
        readonly double started = Time.realtimeSinceStartupAsDouble;
        public void Mark(string stage) => Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null,
            "[GameEntryTiming] unity entry={0} stage={1} elapsedMs={2:F0} frame={3} frameMs={4:F1} utc={5:O}",
            id, stage, (Time.realtimeSinceStartupAsDouble - started) * 1000,
            Time.frameCount, Time.unscaledDeltaTime * 1000, System.DateTime.UtcNow);
    }
}
#endif
