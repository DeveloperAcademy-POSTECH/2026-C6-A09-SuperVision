using UnityEngine;
using System.Linq;

namespace SuperVision.Climbing
{
    /// <summary>
    /// Designer-owned collection of interchangeable hold FBX prefabs.
    /// Add or remove models here; every ClimbingHold can use the same library.
    /// When no library is assigned, Resources/HoldModels is used instead.
    /// </summary>
    [CreateAssetMenu(fileName = "HoldModelLibrary", menuName = "SuperVision/Climbing/Hold Model Library")]
    public sealed class HoldModelLibrary : ScriptableObject
    {
        [SerializeField] private GameObject[] modelPrefabs;
        private static GameObject[] resourceVariants;
        private static bool resourceVariantsLoaded;

        public GameObject GetVariant(string stableKey)
        {
            GameObject[] variants = modelPrefabs != null && modelPrefabs.Length > 0
                ? modelPrefabs
                : GetResourceVariants();
            return PickVariant(variants, stableKey);
        }

        public static GameObject GetResourceVariant(string stableKey)
        {
            return PickVariant(GetResourceVariants(), stableKey);
        }

        private static GameObject[] GetResourceVariants()
        {
            if (!resourceVariantsLoaded)
            {
                resourceVariants = Resources.LoadAll<GameObject>("HoldModels")
                    .Concat(Resources.LoadAll<GameObject>("NewHoldModels/Basic"))
                    .OrderBy(model => model.name, System.StringComparer.Ordinal).ToArray();
                resourceVariantsLoaded = true;
            }
            return resourceVariants;
        }

        private static GameObject PickVariant(GameObject[] variants, string stableKey)
        {
            if (variants == null || variants.Length == 0)
                return null;

            int hash = 17;
            foreach (char character in stableKey ?? string.Empty)
                hash = hash * 31 + character;
            int startIndex = (hash & 0x7fffffff) % variants.Length;
            for (int offset = 0; offset < variants.Length; offset++)
            {
                GameObject candidate = variants[(startIndex + offset) % variants.Length];
                if (candidate != null)
                    return candidate;
            }
            return null;
        }
    }
}
