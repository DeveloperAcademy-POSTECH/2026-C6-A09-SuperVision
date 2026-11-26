#!/usr/bin/env python3
"""Generate a disposable Xcode UI-test project using the actual tutorial source."""
from pathlib import Path
import json
import shutil
import tempfile

repo = Path(__file__).resolve().parents[2]
out = Path(tempfile.mkdtemp(prefix="checkpoint-accessibility-", dir="/private/tmp"))
project = out / "TutorialQA.xcodeproj"
(project / "xcshareddata/xcschemes").mkdir(parents=True)
catalog = out / "Tutorial.xcassets"
catalog.mkdir()
for asset in (repo / "Native/Assets/ReachMeasure.xcassets").glob("CheckpointTutorial*.imageset"):
    shutil.copytree(asset, catalog / asset.name)

objects = []
def obj(key, value):
    objects.append(f"{key} = {{ {value} }};")
def config(key, settings):
    obj(key, "isa = XCBuildConfiguration; name = Debug; buildSettings = { " + settings + " };")
def configs(key, config_key):
    obj(key, f"isa = XCConfigurationList; buildConfigurations = ({config_key},); defaultConfigurationIsVisible = 0; defaultConfigurationName = Debug;")

obj("ROOT", "isa = PBXProject; attributes = { LastUpgradeCheck = 2700; }; buildConfigurationList = PROJECT_CONFIGS; compatibilityVersion = \"Xcode 14.0\"; developmentRegion = en; knownRegions = (en,Base,); mainGroup = GROUP; productRefGroup = PRODUCTS; projectDirPath = \"\"; projectRoot = \"\"; targets = (APP,TEST,);")
obj("GROUP", "isa = PBXGroup; children = (APP_SRC,CARD_SRC,LANG_SRC,TEST_SRC,ASSETS,STRINGS,PRODUCTS,); sourceTree = \"<group>\";")
obj("PRODUCTS", "isa = PBXGroup; children = (APP_PRODUCT,TEST_PRODUCT,); name = Products; sourceTree = \"<group>\";")
for key, path in [("APP_SRC", repo / "Tests/CheckpointTutorialAccessibility/App.swift"), ("CARD_SRC", repo / "Native/AppUI/CheckpointTutorialView.swift"), ("LANG_SRC", repo / "Native/AppUI/DYNOAppCapabilities.swift"), ("TEST_SRC", repo / "Tests/CheckpointTutorialAccessibility/AccessibilityTests.swift")]:
    obj(key, f"isa = PBXFileReference; lastKnownFileType = sourcecode.swift; path = {json.dumps(str(path))}; sourceTree = \"<absolute>\";")
    obj(key + "_BUILD", f"isa = PBXBuildFile; fileRef = {key};")
obj("ASSETS", 'isa = PBXFileReference; lastKnownFileType = folder.assetcatalog; path = Tutorial.xcassets; sourceTree = "<group>";')
obj("STRINGS", f'isa = PBXFileReference; lastKnownFileType = text.json.xcstrings; path = {json.dumps(str(repo / "Native/Assets/Interface.xcstrings"))}; sourceTree = "<absolute>";')
obj("STRINGS_BUILD", "isa = PBXBuildFile; fileRef = STRINGS;")
obj("ASSETS_BUILD", "isa = PBXBuildFile; fileRef = ASSETS;")
obj("APP_PRODUCT", 'isa = PBXFileReference; explicitFileType = wrapper.application; path = TutorialQA.app; sourceTree = BUILT_PRODUCTS_DIR;')
obj("TEST_PRODUCT", 'isa = PBXFileReference; explicitFileType = wrapper.cfbundle; path = TutorialQATests.xctest; sourceTree = BUILT_PRODUCTS_DIR;')
obj("APP_SOURCES", "isa = PBXSourcesBuildPhase; buildActionMask = 2147483647; files = (APP_SRC_BUILD,CARD_SRC_BUILD,LANG_SRC_BUILD,); runOnlyForDeploymentPostprocessing = 0;")
obj("TEST_SOURCES", "isa = PBXSourcesBuildPhase; buildActionMask = 2147483647; files = (TEST_SRC_BUILD,); runOnlyForDeploymentPostprocessing = 0;")
obj("RESOURCES", "isa = PBXResourcesBuildPhase; buildActionMask = 2147483647; files = (ASSETS_BUILD,STRINGS_BUILD,); runOnlyForDeploymentPostprocessing = 0;")
obj("APP", 'isa = PBXNativeTarget; buildConfigurationList = APP_CONFIGS; buildPhases = (APP_SOURCES,RESOURCES,); buildRules = (); dependencies = (); name = TutorialQA; productName = TutorialQA; productReference = APP_PRODUCT; productType = "com.apple.product-type.application";')
obj("TEST", 'isa = PBXNativeTarget; buildConfigurationList = TEST_CONFIGS; buildPhases = (TEST_SOURCES,); buildRules = (); dependencies = (DEPENDENCY,); name = TutorialQATests; productName = TutorialQATests; productReference = TEST_PRODUCT; productType = "com.apple.product-type.bundle.ui-testing";')
obj("PROXY", 'isa = PBXContainerItemProxy; containerPortal = ROOT; proxyType = 1; remoteGlobalIDString = APP; remoteInfo = TutorialQA;')
obj("DEPENDENCY", "isa = PBXTargetDependency; target = APP; targetProxy = PROXY;")
config("PROJECT_DEBUG", 'SDKROOT = xros; SUPPORTED_PLATFORMS = "xros xrsimulator"; XROS_DEPLOYMENT_TARGET = 26.0; SWIFT_VERSION = 5.0; SWIFT_OPTIMIZATION_LEVEL = "-Onone"; SWIFT_ACTIVE_COMPILATION_CONDITIONS = DEBUG; TARGETED_DEVICE_FAMILY = 7; CODE_SIGNING_ALLOWED = NO;')
config("APP_DEBUG", 'PRODUCT_NAME = TutorialQA; PRODUCT_BUNDLE_IDENTIFIER = com.supervision.TutorialQA; GENERATE_INFOPLIST_FILE = YES; INFOPLIST_KEY_UIApplicationSceneManifest_Generation = YES; INFOPLIST_KEY_UIApplicationSupportsMultipleScenes = YES;')
config("TEST_DEBUG", 'PRODUCT_NAME = TutorialQATests; PRODUCT_BUNDLE_IDENTIFIER = com.supervision.TutorialQATests; GENERATE_INFOPLIST_FILE = YES; TEST_TARGET_NAME = TutorialQA;')
for prefix in ["PROJECT", "APP", "TEST"]:
    configs(prefix + "_CONFIGS", prefix + "_DEBUG")
(project / "project.pbxproj").write_text("// !$*UTF8*$!\n{ archiveVersion = 1; classes = {}; objectVersion = 56; objects = {\n" + "\n".join(objects) + "\n}; rootObject = ROOT; }\n")
(project / "xcshareddata/xcschemes/TutorialQA.xcscheme").write_text('''<?xml version="1.0" encoding="UTF-8"?>
<Scheme LastUpgradeVersion="2700" version="1.3">
 <BuildAction parallelizeBuildables="YES" buildImplicitDependencies="YES"><BuildActionEntries><BuildActionEntry buildForTesting="YES" buildForRunning="YES" buildForProfiling="NO" buildForArchiving="NO" buildForAnalyzing="YES"><BuildableReference BuildableIdentifier="primary" BlueprintIdentifier="APP" BuildableName="TutorialQA.app" BlueprintName="TutorialQA" ReferencedContainer="container:TutorialQA.xcodeproj"/></BuildActionEntry></BuildActionEntries></BuildAction>
 <TestAction buildConfiguration="Debug" selectedDebuggerIdentifier="Xcode.DebuggerFoundation.Debugger.LLDB" selectedLauncherIdentifier="Xcode.IDEFoundation.Launcher.LLDB" shouldUseLaunchSchemeArgsEnv="YES"><Testables><TestableReference skipped="NO"><BuildableReference BuildableIdentifier="primary" BlueprintIdentifier="TEST" BuildableName="TutorialQATests.xctest" BlueprintName="TutorialQATests" ReferencedContainer="container:TutorialQA.xcodeproj"/></TestableReference></Testables></TestAction>
 <LaunchAction buildConfiguration="Debug" selectedDebuggerIdentifier="Xcode.DebuggerFoundation.Debugger.LLDB" selectedLauncherIdentifier="Xcode.IDEFoundation.Launcher.LLDB" launchStyle="0" useCustomWorkingDirectory="NO" ignoresPersistentStateOnLaunch="NO" debugDocumentVersioning="YES" allowLocationSimulation="YES"><BuildableProductRunnable runnableDebuggingMode="0"><BuildableReference BuildableIdentifier="primary" BlueprintIdentifier="APP" BuildableName="TutorialQA.app" BlueprintName="TutorialQA" ReferencedContainer="container:TutorialQA.xcodeproj"/></BuildableProductRunnable></LaunchAction>
</Scheme>''')
print(out)
