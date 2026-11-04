#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.CourseStart
{
    /// <summary>
    /// Visibility-safe tuning for the authored forest. It deliberately preserves the
    /// authored draw ranges, lights, materials, and shadows: the floor and nearby rocks
    /// must never appear late while a player is looking around.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestVisibilityOptimization : MonoBehaviour
    {
        Terrain terrain;
        bool configured;
        bool saved;
        bool originalDrawInstanced;
        bool originalHeightmapLodFrustumCulling;
        Camera occlusionCamera;
        bool originalOcclusionCulling;
        bool savedCameraOcclusionCulling;

        /// <summary>Called after the additive forest scene has located its visual root.</summary>
        public void Configure(GameObject visualRoot, Terrain forestTerrain)
        {
            terrain = forestTerrain;
            configured = visualRoot != null;
            Apply();
        }

        void OnEnable() => Apply();

        void LateUpdate()
        {
            // Unity keeps automatic frustum culling regardless of this setting. Do not opt
            // into baked occlusion here: this source tree is consumed by an external build,
            // so stale or absent PVS data could make the floor and static rocks pop in only
            // after the player moves closer.
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;
            if (mainCamera != occlusionCamera)
            {
                RestoreCameraOcclusionCulling();
                occlusionCamera = mainCamera;
                originalOcclusionCulling = mainCamera.useOcclusionCulling;
                savedCameraOcclusionCulling = true;
                // Apply once for the active course camera. Reassigning the property every
                // frame would overwrite another presentation system's deliberate update.
                mainCamera.useOcclusionCulling = false;
            }
        }

        void OnDisable()
        {
            Restore();
            RestoreCameraOcclusionCulling();
        }

        void Apply()
        {
            if (!configured || terrain == null || saved)
                return;

            originalDrawInstanced = terrain.drawInstanced;
            originalHeightmapLodFrustumCulling = terrain.enableHeightmapLODFrustumCulling;
            saved = true;

            // GPU instancing preserves the same meshes/materials while reducing CPU-side
            // draw submission for terrain foliage on Metal-capable devices. It does not
            // alter the terrain's heightmap, tree, or detail visibility distances.
            terrain.drawInstanced = true;
            // The authored floor is a compact 120m play area. Keep all of its heightmap
            // patches available to XR rather than letting the terrain's per-patch culler
            // drop an edge during a head turn. Regular camera frustum culling still applies
            // to the rest of the scene.
            terrain.enableHeightmapLODFrustumCulling = false;
        }

        void Restore()
        {
            if (!saved || terrain == null)
                return;

            terrain.drawInstanced = originalDrawInstanced;
            terrain.enableHeightmapLODFrustumCulling = originalHeightmapLodFrustumCulling;
            saved = false;
        }

        void RestoreCameraOcclusionCulling()
        {
            if (!savedCameraOcclusionCulling)
                return;
            if (occlusionCamera != null)
                occlusionCamera.useOcclusionCulling = originalOcclusionCulling;
            occlusionCamera = null;
            savedCameraOcclusionCulling = false;
        }
    }
}
#endif
