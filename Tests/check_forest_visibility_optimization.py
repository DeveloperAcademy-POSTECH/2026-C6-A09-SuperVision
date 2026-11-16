#!/usr/bin/env python3
"""Lightweight guardrails for quality-preserving forest visibility optimization."""
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
FOREST = ROOT / "DYNO unity/Assets/Scripts/CourseStart/ForestClimbEnvironment.cs"
OPTIMIZER = ROOT / "DYNO unity/Assets/Scripts/CourseStart/ForestVisibilityOptimization.cs"
CONTROLLER = ROOT / "DYNO unity/Assets/Scripts/CourseStart/DevelopmentCourseController.cs"
PLACEHOLDER = ROOT / "DYNO unity/Assets/Scripts/CourseStart/PlaceholderCourseView.cs"
SHADER = ROOT / "DYNO unity/Assets/Resources/ForestPanoramaFade.shader"
FOREST_SCENE = ROOT / "DYNO unity/Assets/Scenes/Lv_Forest_ClimbEnvironment.unity"
PREVIEW_SCENE = ROOT / "DYNO unity/Assets/Scenes/ReachMeasurement_Preview.unity"
FOREST_ENVIRONMENT = ROOT / "DYNO unity/Assets/Scripts/CourseStart/ForestClimbEnvironment.cs"
PANORAMA_IMPORT = ROOT / "DYNO unity/Assets/Environment360/meadow_4k.exr.meta"
ROCK_MATERIALS = (
    ROOT / "DYNO unity/Assets/Models/Pizza&Games/Realistic Rocks/Materials/M_LittleRock_03_GreenMoss.mat",
    ROOT / "DYNO unity/Assets/Models/Pizza&Games/Realistic Rocks/Materials/M_LittleRock_05_GreenMoss.mat",
    ROOT / "DYNO unity/Assets/Models/Pizza&Games/Realistic Rocks/Materials/M_LittleRock_06_GreenMoss.mat",
)
HOLD_CONTACT = ROOT / "DYNO unity/Assets/Scripts/ExperimentalClimb/OrientedHoldContact.cs"


def require(text: str, needle: str, source: Path) -> None:
    if needle not in text:
        raise AssertionError(f"Missing {needle!r} in {source.relative_to(ROOT)}")


def main() -> None:
    forest = FOREST.read_text()
    optimizer = OPTIMIZER.read_text()
    controller = CONTROLLER.read_text()
    placeholder = PLACEHOLDER.read_text()
    shader = SHADER.read_text()
    forest_scene = FOREST_SCENE.read_text()
    preview_scene = PREVIEW_SCENE.read_text()
    forest_environment = FOREST_ENVIRONMENT.read_text()
    panorama_import = PANORAMA_IMPORT.read_text()
    hold_contact = HOLD_CONTACT.read_text()

    require(forest, "SetEnvironmentReveal", FOREST)
    require(forest, "PrewarmFinalPresentation", FOREST)
    require(forest, "System.Action<float> setEnvironmentReveal", FOREST)
    require(forest, "rendererBatchSize = Mathf.Max(1, rendererBatchSize)", FOREST)
    require(forest, "grassClusterBatchSize = Mathf.Max(1, grassClusterBatchSize)", FOREST)
    require(placeholder, "PrewarmEnvironmentPresentation", PLACEHOLDER)
    require(placeholder, "PrewarmFinalPresentation(SetEnvironmentReveal)", PLACEHOLDER)
    require(controller, "yield return courseView.PrewarmEnvironmentPresentation()", CONTROLLER)
    require(forest, "panoramaDome.SetActive(false);", FOREST)
    require(forest, "visibilityOptimization.Configure(visualRoot, floorTerrain)", FOREST)
    require(shader, "ZTest LEqual", SHADER)
    if "unity_ColorSpaceDouble" in shader:
        raise AssertionError("Panorama shader must not use unavailable visionOS Metal skybox globals")
    require(placeholder, "public bool AreHoldVisualsReady", PLACEHOLDER)
    require(placeholder, "public void PrimeHoldReveal()", PLACEHOLDER)
    require(controller, "holdVisualReadyDeadline", CONTROLLER)
    require(controller, "courseView.PrimeHoldReveal()", CONTROLLER)
    require(placeholder, "renderer.forceRenderingOff = !visible", PLACEHOLDER)
    require(hold_contact, "!renderer.enabled", HOLD_CONTACT)
    require(optimizer, "mainCamera.useOcclusionCulling = false", OPTIMIZER)
    require(optimizer, "terrain.drawInstanced = true", OPTIMIZER)
    require(optimizer, "terrain.enableHeightmapLODFrustumCulling = false", OPTIMIZER)
    if "terrain.treeDistance =" in optimizer or "terrain.detailObjectDistance =" in optimizer:
        raise AssertionError("Visibility optimizer must preserve authored terrain draw distances")
    if "shadowCastingMode" in optimizer or "receiveShadows" in optimizer:
        raise AssertionError("Visibility optimizer must not change shadow settings")
    if "m_DynamicOccludee: 1" in forest_scene or "m_SmallMeshCulling: 1" in forest_scene:
        raise AssertionError("Forest boulders must not be dynamically occluded or small-mesh culled")
    require(preview_scene, "m_AllowHDROutput: 0", PREVIEW_SCENE)
    require(forest_environment, "const int longitudeSegments = 128", FOREST_ENVIRONMENT)
    require(forest_environment, "const int latitudeSegments = 64", FOREST_ENVIRONMENT)
    require(forest_environment, "mesh.uv = uvs", FOREST_ENVIRONMENT)
    require(forest_environment, 'panoramaMaterial.SetColor("_Tint", tint)', FOREST_ENVIRONMENT)
    if "tint.r * 2f" in forest_environment:
        raise AssertionError("Panorama tint must preserve the authored Skybox value without exposure doubling")
    require(shader, "float2 uv = input.uv", SHADER)
    if "atan2(" in shader or "asin(" in shader:
        raise AssertionError("Panorama must use authored mesh UVs rather than coarse direction interpolation")
    for material in ROCK_MATERIALS:
        require(material.read_text(), "- _Cull: 0", material)
    require(panorama_import, "buildTarget: VisionOS\n    maxTextureSize: 4096\n    resizeAlgorithm: 0\n    textureFormat: 4\n    textureCompression: 0", PANORAMA_IMPORT)

    print("FOREST_VISIBILITY_OPTIMIZATION_PASSED")


if __name__ == "__main__":
    main()
