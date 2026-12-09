#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.iOS.Xcode;
using System.IO;
using System.Reflection;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SuperVision.CourseStart;

public static class ReachUnityParityChecks
{
    const string Key="ReachUnity.ParityChecks";

    static void RequireArrowHighlight(Transform path, int firstAhead, int highlighted)
    {
        var properties = new MaterialPropertyBlock();
        for (int i = 0; i < path.childCount; i++)
        {
            var arrow = path.GetChild(i);
            arrow.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
            bool active = i >= firstAhead && i < firstAhead + highlighted;
            var tint = properties.GetColor("_BaseColor");
            Require(active ? tint.a > .9f && arrow.localScale.x > 1f : Mathf.Abs(tint.a - .35f) < .001f && arrow.localScale.x == 1f,
                "Only upcoming chevrons stand out at the ball's current progress");
        }
    }
    static double entered;
    public static void VerifyBatch() {
        ReachMeasurementSetup.OpenPreview();
        SessionState.SetBool(Key,true); EditorApplication.isPlaying=true;
    }
    [InitializeOnLoadMethod] static void Resume() {
        if(!SessionState.GetBool(Key,false)) return;
        entered=EditorApplication.timeSinceStartup; EditorApplication.update+=Check;
    }
    static void Check() {
        if(!EditorApplication.isPlaying || EditorApplication.timeSinceStartup-entered<2) return;
        EditorApplication.update-=Check; SessionState.SetBool(Key,false);
        try {
            var bridge=UnityEngine.Object.FindFirstObjectByType<ReachUnityPlatformBridge>();
            Require(bridge!=null && bridge.enabled,"Measurement bridge is attached to the scene");
            var profile=AssetDatabase.LoadAssetAtPath<BuildProfile>("Assets/Settings/Build Profiles/ReachMeasure-visionOS.asset");
            Require(profile!=null && profile.overrideGlobalScenes && profile.scenes.Length>0 &&
                profile.scenes[0].enabled && profile.scenes[0].path==ReachMeasurementSetup.ScenePath,
                "Measurement profile starts with the measurement scene");
            var matrix=Matrix4x4.TRS(new Vector3(1,2,3),Quaternion.Euler(0,90,0),Vector3.one);
            var canonical=ReachUnityPlatformBridge.CanonicalMatrix(matrix);
            Require(canonical.Length==16 && canonical[12]==1 && canonical[13]==2 && canonical[14]==-3,"Handedness/translation");
            var front=matrix.MultiplyPoint3x4(Vector3.forward);
            var converted=new Vector3(canonical[12]-canonical[8],canonical[13]-canonical[9],canonical[14]-canonical[10]);
            Require(Vector3.Distance(converted,new Vector3(front.x,front.y,-front.z))<.00001f,"Rotation reflection");
            Require(RenderSettings.skybox==null && !RenderSettings.fog,"No measurement skybox/fog");
            var camera=Camera.main;
            Require(camera!=null && camera.clearFlags==CameraClearFlags.SolidColor && camera.backgroundColor==Color.clear,"Transparent measurement camera");
            var trackingSpace=camera.transform.parent;
            Require(trackingSpace!=null,"Head camera has a tracking space");
            var additional=camera.GetComponent<UniversalAdditionalCameraData>();
            Require(additional==null || !additional.renderPostProcessing,"Postprocessing disabled");
            foreach(var volume in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                Require(!volume.enabled,"No active measurement volume");
            Require(PlayerSettings.preserveFramebufferAlpha,"Passthrough alpha preserved");
            var sample=UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            int handMeshes=0;
            foreach(var node in sample) if(node.name=="Right Hand Tracking") {
                foreach(var renderer in node.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
                    handMeshes++; Require(!renderer.enabled,"Sample hand mesh hidden");
                }
                foreach(var component in node.GetComponentsInChildren<MonoBehaviour>(true)) {
                    if(component.GetType().Name=="XRHandMeshController") Require(!component.enabled,"Sample mesh cannot re-enable");
                    if(component.GetType().Name=="XRHandTrackingEvents") Require(component.enabled,"Tracking events preserved");
                }
            }
            Require(handMeshes>0,"Sample hand checked");
            var native=typeof(ReachUnityPlatformBridge).GetMethod("NativeHand",BindingFlags.Instance|BindingFlags.NonPublic);
            var rawFlags=new[]{1,1,1,1,1,1,1,0,3,2};
            var rawPositions=new[]{.1f,1.2f,-.5f,.1f,1.28f,-.5f, -.1f,1.2f,-.4f,0,0,0,
                .06f,.025f, .1f,1.24f,-.5f, -.1f,1.24f,-.4f};
            var sourceTimes=new[]{42.0,43.0};
            var observed=(ReachUnityPlatformBridge.Hand)native.Invoke(bridge,new object[]{rawFlags,rawPositions,sourceTimes,new int[2],0});
            var expected=trackingSpace.TransformPoint(new Vector3(.1f,1.2f,.5f));
            Require(observed.tracked && observed.skeletonKnown && observed.skeletonAvailable && observed.wristValid && observed.knuckleValid,"Native skeleton flags");
            Require(Vector3.Distance(new Vector3(observed.wrist.x,observed.wrist.y,observed.wrist.z),new Vector3(expected.x,expected.y,-expected.z))<.00001f,"Native raw anchor coordinates");
            Require(Mathf.Abs(observed.sourceAge-.06f)<.00001f && observed.sourceTime==sourceTimes[0],"Native sample age and timestamp preserved");
            Require(observed.trackedKnuckleCount==3 && observed.trackedPalmCenter!=null,"Left palm presence and knuckle count");
            var right=(ReachUnityPlatformBridge.Hand)native.Invoke(bridge,new object[]{rawFlags,rawPositions,sourceTimes,new int[2],1});
            var rightPalm=trackingSpace.TransformPoint(new Vector3(-.1f,1.24f,.4f));
            Require(right.trackedKnuckleCount==2 && right.trackedPalmCenter!=null && !right.knuckleValid && right.sourceTime==sourceTimes[1] &&
                Vector3.Distance(new Vector3(right.trackedPalmCenter.x,right.trackedPalmCenter.y,right.trackedPalmCenter.z),new Vector3(rightPalm.x,rightPalm.y,-rightPalm.z))<.00001f,
                "Right palm uses its own measured centroid and timestamp even when the middle knuckle is hidden");
            rawFlags[8]=1;
            rawFlags[2]=0;
            observed=(ReachUnityPlatformBridge.Hand)native.Invoke(bridge,new object[]{rawFlags,rawPositions,sourceTimes,new int[2],0});
            Require(!observed.wristValid && observed.knuckleValid && observed.trackedPalmCenter!=null,"One native knuckle provides a palm observation");
            rawFlags[8]=0;
            rawFlags[2]=1;
            var defaultPalm=(ReachUnityPlatformBridge.Hand)native.Invoke(bridge,new object[]{rawFlags,rawPositions,sourceTimes,new[]{2,0},0});
            var calibratedPalm=(ReachUnityPlatformBridge.Hand)native.Invoke(bridge,new object[]{rawFlags,rawPositions,sourceTimes,new[]{1,0},0});
            Require(defaultPalm.defaultComparisonPalmValid && defaultPalm.defaultComparisonPalm!=null && !defaultPalm.wristReferencedPalmValid &&
                defaultPalm.trackedPalmCenter==null && calibratedPalm.defaultComparisonPalm==null &&
                calibratedPalm.wristReferencedPalmValid,"Comparison-only default and calibrated palm stay distinct");
            var point=new ReachUnityPlatformBridge.Point(new Vector3(.2f,1.1f,.4f));
            var progress=new ReachSpatialProgressState {visible=true,stream="parity",attempt="arm",sequence=1,generatedAt=ReachSpatialProgressInbox.Now,
                instructionAnchor=point,anchor=point,right=new ReachUnityPlatformBridge.Point(Vector3.right),
                up=new ReachUnityPlatformBridge.Point(Vector3.up),forward=new ReachUnityPlatformBridge.Point(Vector3.forward)};
            var packet=new ReachUnityPlatformBridge.Display { hasGuidanceBall=true,guidanceBall=point,spatialProgress=progress,
                hasPalm=true,hasStart=true,showStartMarker=true,palm=point,start=point,
                radius=.07f,trail=new[]{point},guides=new[]{point} };
            string json=JsonUtility.ToJson(packet);
            bridge.Render(JsonUtility.FromJson<ReachUnityPlatformBridge.Display>(json));
            var start=bridge.transform.Find("Saved palm start position");
            Require(start!=null && start.gameObject.activeSelf && Vector3.Distance(start.position,new Vector3(.2f,1.1f,.4f))<.00001f,"Captured palm return marker mapping");
            var tint=start.GetComponent<Renderer>().sharedMaterial.color;
            Require(Mathf.Abs(start.localScale.x-2*packet.radius)<.00001f && tint==new Color(1f,1f,1f,.5f),"White return sphere matches the measured radius and transparency");
            var measuredHand=bridge.transform.Find("Observed palm (blue, measured)");
            var guide=bridge.transform.Find("Automatic guidance ball (not measured hand)");
            Require(measuredHand!=null && !measuredHand.gameObject.activeSelf,"Debug palm is hidden");
            Require(guide!=null && guide.gameObject.activeSelf,"Guidance ball shown");
            var guideMesh=guide.GetComponent<MeshFilter>();
            Require(guideMesh!=null && AssetDatabase.GetAssetPath(guideMesh.sharedMesh)=="Assets/Models/ReachGuidanceSphere.asset",
                "The guidance ball uses a smooth sphere with no etched pattern");
            var guideRenderer=guideMesh.GetComponent<MeshRenderer>();
            var guideMaterials=guideRenderer.sharedMaterials;
            Require(guideMesh.sharedMesh.subMeshCount==1 && guideMaterials.Length==1 &&
                guideMaterials[0].shader.name=="Universal Render Pipeline/Lit" && guideMaterials[0].name=="M_Ball_G" &&
                guideRenderer.shadowCastingMode==ShadowCastingMode.Off && !guideRenderer.receiveShadows,
                "The smooth sphere uses the original lit green material without cast or received shadows");
            var guideSize=guideRenderer.localBounds.size;
            float diameter=Mathf.Max(guideSize.x,guideSize.y,guideSize.z)*Mathf.Abs(guideMesh.transform.lossyScale.x);
            Require(Mathf.Abs(diameter-.12f)<.001f && guide.GetComponentInChildren<Collider>()==null,
                "Guidance ball keeps its 12 cm visual diameter without adding a collider");
            var previewStart = new Vector3(.2f,1.1f,.4f);
            var previewPoint = new Vector3(.26f,1.18f,.49f);
            var previewEnd = new Vector3(.35f,1.25f,.51f);
            packet.pathPreview = new[] { new ReachUnityPlatformBridge.Point(previewStart),
                new ReachUnityPlatformBridge.Point(previewPoint), new ReachUnityPlatformBridge.Point(previewEnd),
                new ReachUnityPlatformBridge.Point(new Vector3(.43f,1.27f,.55f)),
                new ReachUnityPlatformBridge.Point(new Vector3(.50f,1.20f,.60f)),
                new ReachUnityPlatformBridge.Point(new Vector3(.54f,1.12f,.63f)),
                new ReachUnityPlatformBridge.Point(new Vector3(.57f,1.05f,.67f)),
                new ReachUnityPlatformBridge.Point(new Vector3(.60f,1.00f,.69f)),
                new ReachUnityPlatformBridge.Point(new Vector3(.63f,.98f,.71f)),
                new ReachUnityPlatformBridge.Point(new Vector3(.66f,.95f,.74f)) };
            bridge.Render(packet);
            var path = bridge.transform.Find("Reach path preview");
            Require(path != null && path.gameObject.activeSelf && path.childCount == 8,
                "All interior samples show chevrons while the ball waits");
            RequireArrowHighlight(path, 0, 6);
            var arrow = path.GetChild(0);
            var tangent = Vector3.ProjectOnPlane(previewEnd - previewStart, previewPoint - camera.transform.position).normalized;
            Require(Vector3.Distance(arrow.position, previewPoint) < .00001f && Vector3.Dot(arrow.up, tangent) > .9999f,
                "The chevron uses the existing world position and faces along the projected path");
            packet.guidanceProgress = .34;
            packet.guidanceBall = new ReachUnityPlatformBridge.Point(Vector3.Lerp(previewEnd, new Vector3(.43f,1.27f,.55f), .04f));
            bridge.Render(packet);
            RequireArrowHighlight(path, 3, 5);
            bridge.Render(packet);
            RequireArrowHighlight(path, 3, 5);
            packet.guidanceProgress = .7;
            bridge.Render(packet);
            RequireArrowHighlight(path, 6, 2);
            packet.showTrail = true;
            packet.trailKey = "parity/left/path";
            packet.trail = new[] { point, new ReachUnityPlatformBridge.Point(previewPoint) };
            packet.trailSegments = new[] { 0, 0 };
            bridge.Render(packet);
            Require(path.gameObject.activeSelf && GameObject.Find("Reach observed hand trail") != null,
                "The guide arrows and the observed trail are both visible during measurement");
            packet.pathPreview = null;
            bridge.Render(packet);
            Require(!path.gameObject.activeSelf && GameObject.Find("Reach observed hand trail") != null,
                "Ending the guide hides the arrows while leaving the observed trail visible");
            packet.showTrail = false;
            packet.guidanceBall=new ReachUnityPlatformBridge.Point(new Vector3(.4f,1.1f,.55f));
            bridge.Render(packet);
            Require(Vector3.Distance(guide.position,new Vector3(.4f,1.1f,.55f))<.00001f,
                "The sphere follows the existing guide position");
            Require(Vector3.Distance(start.position,new Vector3(.2f,1.1f,.4f))<.00001f && Vector3.Distance(start.position,guide.position)>.1f,"Saved start is independent of guide motion");
            Require(bridge.transform.Find("Observed trail")==null && bridge.transform.Find("Guide")==null,"Decorative pools not allocated");
            var local=trackingSpace.localToWorldMatrix;
            bridge.Render(packet); bridge.Render(packet);
            Require(trackingSpace.localToWorldMatrix==local && bridge.enabled,"Rendering preserves tracking transform and bridge");
            progress.sequence++;
            progress.generatedAt = ReachSpatialProgressInbox.Now;
            progress.attempt = "right-retry";
            progress.state = "sweepRetry";
            progress.handLabel = "오른손";
            progress.instruction = "정확한 측정을 위해\n한 번 더 진행하겠습니다.";
            progress.feedbackID = "right-retry/once";
            progress.feedbackKind = "sweepRetry";
            packet.guidanceBall = point;
            packet.showStartMarker = false;
            bridge.Render(packet);
            var retryPanel = GameObject.Find("Reach Figma ball instruction");
            Require(retryPanel != null && guide.gameObject.activeSelf &&
                Array.Exists(retryPanel.GetComponentsInChildren<UnityEngine.UI.Text>(), label => label.text == progress.instruction) &&
                bridge.transform.Find("Reach retry sparkles") == null,
                "A right-arm retry keeps the ball and retry instruction visible without spawning the stars");
            bridge.Render(new ReachUnityPlatformBridge.Display());
            Require(!start.gameObject.activeSelf && !measuredHand.gameObject.activeSelf && !guide.gameObject.activeSelf,"Loss hides visuals");
            var markerMaterial=typeof(ReachUnityPlatformBridge).GetField("markerMaterial",BindingFlags.Instance|BindingFlags.NonPublic);
            using(var stroke=new ReachObservedTrail(bridge.transform,(Material)markerMaterial.GetValue(bridge))) {
                var line=new ReachUnityPlatformBridge.Display { showTrail=true,trailKey="left/one",trailSegments=new[]{0,0},
                    trail=new[]{new ReachUnityPlatformBridge.Point(new Vector3(0,1,.4f)),new ReachUnityPlatformBridge.Point(new Vector3(1,1,.4f))} };
                stroke.Apply(line,Matrix4x4.identity);Require(stroke.SegmentCount==1,"A continuous edge joins adjacent observations");
                var drawn=GameObject.Find("Reach observed hand trail");
                Require(drawn.GetComponent<MeshFilter>().sharedMesh.bounds.max.x>.98f,"Full observed span");
                Require(Mathf.Abs(drawn.GetComponent<MeshFilter>().sharedMesh.bounds.center.z-.4f)<.002f,"Canonical Z converted exactly once");
                line.showTrail=false;stroke.Apply(line,Matrix4x4.identity);Require(stroke.SegmentCount==0 && !drawn.activeSelf,"Inactive display hides mesh");
                line.showTrail=true;stroke.Apply(line,Matrix4x4.identity);Require(stroke.SegmentCount>0,"Visible display uses existing history");
                line.trailSegments=new[]{0,1};line.trail=(ReachUnityPlatformBridge.Point[])line.trail.Clone();
                stroke.Apply(line,Matrix4x4.identity);Require(stroke.SegmentCount==0,"No line across tracking gap");
                line.trail=new[]{new ReachUnityPlatformBridge.Point(Vector3.zero),new ReachUnityPlatformBridge.Point(Vector3.right*1000)};
                line.trailSegments=new[]{0,0};stroke.Apply(line,Matrix4x4.identity);Require(stroke.SegmentCount>0 && stroke.SegmentCount<=ReachObservedTrail.MaximumSegments && drawn.GetComponent<MeshFilter>().sharedMesh.bounds.max.x>998,"Bounded full-span solid geometry");
                line.trailKey="";stroke.Apply(line,Matrix4x4.identity);Require(stroke.SegmentCount==0,"End releases movement mesh");
            }
            Debug.Log("[ReachUnity] PARITY ADAPTER PLAY VERIFIED: scene, legacy isolation, handedness, rotation, native skeleton/joint validity, native coordinates/age, packets, saved palm start sphere, loss visibility. Synthetic inputs only.");
            EditorApplication.Exit(0);
        } catch(Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    static void Require(bool condition,string title) { if(!condition) throw new Exception(title); }
    public static void VerifyExportBatch() {
        try {
            string fixture=Environment.GetEnvironmentVariable("C6_EXPORT_FIXTURE");
            Require(!string.IsNullOrEmpty(fixture),"Missing fixture path");
            BuildProfile.SetActiveBuildProfile(null);
            EditorBuildSettings.scenes=ForestEnvironmentSceneSetup.MainAndForestScenes;
            var apply=typeof(SuperVisionVisionOSPostprocessor).GetMethod("Apply",BindingFlags.Static|BindingFlags.NonPublic);
            apply.Invoke(null,new object[]{fixture});
            var info=new PlistDocument();info.ReadFromFile(Path.Combine(fixture,"Info.plist"));
            Require(info.root.values.ContainsKey("NSWorldSensingUsageDescription"),"Environment permission description");
            Require(File.ReadAllText(Path.Combine(fixture,"VisionOSSettings.swift")).Contains("ImmersionStyle = .mixed"),"Measurement mixed default");
            Require(File.ReadAllText(Path.Combine(fixture,"VisionOSSettings.swift")).Contains("Visibility = .visible"),"Real hands visible");
            var configurations=info.root["UIApplicationSceneManifest"].AsDict()["UISceneConfigurations"].AsDict()["CPSceneSessionRoleImmersiveSpaceApplication"].AsArray();
            foreach(var entry in configurations.values) Require(entry.AsDict()["UISceneInitialImmersionStyle"].AsString()=="UIImmersionStyleMixed","Initial mixed immersion");
            Require(Directory.Exists(Path.Combine(fixture,"SuperVision/ReachMeasure.xcassets/ReachInk.colorset")),"Original theme resources");
            var project=new PBXProject();string projectPath=Path.Combine(fixture,"Unity-VisionOS.xcodeproj/project.pbxproj");project.ReadFromFile(projectPath);
            string guid=project.FindFileGuidByProjectPath("SuperVision/AppUI/ReachMeasure/ReachSession.swift");
            Require(!string.IsNullOrEmpty(guid),"Original session registered");
            apply.Invoke(null,new object[]{fixture});project.ReadFromFile(projectPath);
            Require(project.FindFileGuidByProjectPath("SuperVision/AppUI/ReachMeasure/ReachSession.swift")==guid,"Idempotent registration");
            Require(File.ReadAllText(Path.Combine(fixture,"UnityMetalMainApp.swift")).Contains("RehabSettingsBridgePOCView()"),"Measurement uses the title/measurement window router");
            Require(File.ReadAllText(Path.Combine(fixture,"UnityCompositorSpace.swift")).Contains("spaceID: \"ReachMeasurementSpace\", style: .mixed, hands: .visible"),"Dedicated mixed space for automatic hand tracking");
            // The measurement-only settings must not leak into a climbing export.
            File.WriteAllText(Path.Combine(fixture,"VisionOSSettings.swift"),"import SwiftUI\nvar VisionOSImmersionStyle: ImmersionStyle = .full\nvar VisionOSUpperLimbVisibility: Visibility = .hidden\n");
            foreach(var entry in configurations.values) entry.AsDict().SetString("UISceneInitialImmersionStyle","UIImmersionStyleFull");
            File.WriteAllText(Path.Combine(fixture,"Info.plist"),info.WriteToString());
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ForestEnvironmentScene.Path,true)};
            apply.Invoke(null,new object[]{fixture});
            Require(File.ReadAllText(Path.Combine(fixture,"VisionOSSettings.swift")).Contains("ImmersionStyle = .full"),"Forest-only export immersion unchanged");
            Require(File.ReadAllText(Path.Combine(fixture,"VisionOSSettings.swift")).Contains("Visibility = .hidden"),"Forest-only export hand visibility unchanged");
            var climbingInfo=new PlistDocument();climbingInfo.ReadFromFile(Path.Combine(fixture,"Info.plist"));
            var climbingConfigurations=climbingInfo.root["UIApplicationSceneManifest"].AsDict()["UISceneConfigurations"].AsDict()["CPSceneSessionRoleImmersiveSpaceApplication"].AsArray();
            foreach(var entry in climbingConfigurations.values) Require(entry.AsDict()["UISceneInitialImmersionStyle"].AsString()=="UIImmersionStyleFull","Forest-only export initial style unchanged");
            EditorBuildSettings.scenes=ForestEnvironmentSceneSetup.MainAndForestScenes;
            File.Delete(Path.Combine(fixture,"Il2CppOutputProject/Source/il2cppOutput/fixture.cpp"));
            bool refused=false;
            try { apply.Invoke(null,new object[]{fixture}); }
            catch(TargetInvocationException error) { refused=error.InnerException is InvalidOperationException; }
            Require(refused,"Stale IL2CPP export must be refused");
            Debug.Log("[ReachUnity] POSTPROCESS FIXTURE VERIFIED: source/resources, permissions, mixed mode, idempotency, stale export refusal. Not a player build.");
            Debug.Log("[ReachUnity] VISIONOS_BUILD_SUPPORT="+BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.VisionOS,BuildTarget.VisionOS));
            EditorApplication.Exit(0);
        } catch(Exception error) { Debug.LogException(error);EditorApplication.Exit(1); }
    }
    public static void ExportParityBatch() {
        try {
            string output=Environment.GetEnvironmentVariable("C6_PARITY_EXPORT");
            PlayerSettings.VisionOS.sdkVersion=VisionOSSdkVersion.Device;
            Require(EditorUserBuildSettings.activeBuildTarget==BuildTarget.VisionOS,"Launch Unity with -buildTarget VisionOS; the visionOS package postprocessor is compiled only for the active platform.");
            Require(!string.IsNullOrEmpty(output) && !Directory.Exists(output),"Export requires a fresh output folder");
            BuildProfile.SetActiveBuildProfile(null);
            EditorBuildSettings.scenes=ForestEnvironmentSceneSetup.MainAndForestScenes;
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{ReachMeasurementSetup.ScenePath,ForestEnvironmentScene.Path},target=BuildTarget.VisionOS,
                locationPathName=output,options=BuildOptions.None });
            Require(report.summary.result==BuildResult.Succeeded,"visionOS export failed: "+report.summary.result);
            Require(File.Exists(Path.Combine(output,"ReachMeasureIntegration.json")),"Full measurement postprocess did not finish");
            Require(File.Exists(Path.Combine(output,"SuperVision/AppUI/ReachMeasure/ReachSession.swift")),"Original session missing from export");
            Require(File.ReadAllText(Path.Combine(output,"ReachMeasureIntegration.json")).Contains("ARKit-native"),"Native skeleton validity integration missing");
            Debug.Log("[ReachUnity] FRESH VISIONOS EXPORT SUCCEEDED: "+output);
            EditorApplication.Exit(0);
        } catch(Exception error) { Debug.LogException(error);EditorApplication.Exit(1); }
    }
}
#endif
