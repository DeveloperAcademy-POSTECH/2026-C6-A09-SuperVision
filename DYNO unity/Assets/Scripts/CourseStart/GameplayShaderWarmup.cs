#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections;
using UnityEngine;

namespace SuperVision.CourseStart
{
    /// <summary>
    /// Moves the first-use Metal program creation out of the immersive-game
    /// transition. The collection is deliberately small and is warmed one variant
    /// per frame so a cold device never has to compile the whole entry frame at once.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameplayShaderWarmup : MonoBehaviour
    {
        const string ResourceName = "GameplayShaderWarmup";
        static GameplayShaderWarmup instance;
        ShaderVariantCollection collection;
        bool completed;

        public static bool IsComplete => instance != null && instance.completed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => Begin();

        public static void Begin()
        {
            if (instance != null) return;
            var host = new GameObject("Gameplay shader warmup");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<GameplayShaderWarmup>();
        }

        public static IEnumerator WaitForCompletion()
        {
            Begin();
            while (instance != null && !instance.completed)
                yield return null;
        }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            collection = Resources.Load<ShaderVariantCollection>(ResourceName);
            if (collection == null || collection.variantCount == 0)
            {
                completed = true;
                Debug.LogWarning("[GameplayShaderWarmup] Missing or empty warmup collection; continuing without a gate.");
                return;
            }
            Debug.Log($"[GameplayShaderWarmup] Starting {collection.variantCount} entry variants.");
        }

        void Update()
        {
            if (completed) return;
            // Metal can still create pipeline state lazily, but spreading Unity's
            // program creation across title frames avoids the cold-entry burst.
            completed = collection.WarmUpProgressively(1);
            if (completed)
                Debug.Log($"[GameplayShaderWarmup] Ready: {collection.variantCount} entry variants.");
        }
    }
}
#endif
