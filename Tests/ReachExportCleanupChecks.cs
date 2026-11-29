#if UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.iOS.Xcode;
using UnityEngine;

// Actual PBXProject API; operate only on a temporary copy, never on the supplied export.
public static class ReachExportCleanupChecks {
    static int count;
    static void Check(bool value,string message) {if(!value)throw new Exception(message);count++;Debug.Log("PASS "+message);}
    public static void Run() {
        string root=Path.Combine(Path.GetTempPath(),"ReachExportCleanup-"+Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(root);
            SuperVisionVisionOSPostprocessor.RequireCurrentMeasurementInterop(root);
            string cppRoot=Path.Combine(root,"Il2CppOutputProject/Source/il2cppOutput");
            Directory.CreateDirectory(cppRoot);
            string bridge=Path.Combine(cppRoot,"Assembly-CSharp__1.cpp");
            File.WriteAllText(bridge,"IL2CPP_EXTERN_C void DEFAULT_CALL RC_ReachSpeak(char*);");
            SuperVisionVisionOSPostprocessor.RequireCurrentMeasurementInterop(root);
            File.AppendAllText(bridge,"\nIL2CPP_EXTERN_C void DEFAULT_CALL RC_MeasurementSetActive(int32_t);");
            bool requiresReexport=false;
            try { SuperVisionVisionOSPostprocessor.RequireCurrentMeasurementInterop(root); }
            catch(InvalidOperationException) { requiresReexport=true; }
            Check(requiresReexport,"old generated player requires a Unity re-export");
            string fixture=Environment.GetEnvironmentVariable("REACH_EXPORT_PBX_FIXTURE");
            var project=new PBXProject();project.ReadFromFile(fixture);
            string app=project.TargetGuidByName("Unity-VisionOS"),framework=project.TargetGuidByName("UnityFramework");
            Check(!string.IsNullOrEmpty(app)&&!string.IsNullOrEmpty(framework),"real export PBX fixture has required targets");
            const string unrelated="UserOwned/ReachRegionView.swift";
            string other=project.AddFile(unrelated,unrelated,PBXSourceTree.Source);project.AddFileToBuild(app,other);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root,unrelated)));File.WriteAllText(Path.Combine(root,unrelated),"// preserve custom viewer");
            string[] retiredFiles={
                "SuperVision/AppUI/ReachMeasure/ReachRegionView.swift",
                "SuperVision/AppUI/ReachMeasure/TrackingGapSummary.swift",
                "SuperVision/AppUI/ReachMeasure/MovementInstructionVideo.swift",
                "SuperVision/AppUI/ReachMeasure/MovementSketch.swift",
                "Libraries/Plugins/Native/ReachMeasurementPlugin.swift"
            };
            foreach(string path in retiredFiles) {
                string existing=project.FindFileGuidByProjectPath(path);
                string guid=string.IsNullOrEmpty(existing)?project.AddFile(path,path,PBXSourceTree.Source):existing;
                project.AddFileToBuild(app,guid);project.AddFileToBuild(framework,guid);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root,path)));File.WriteAllText(Path.Combine(root,path),"// retired measurement source");
            }
            const string videos="SuperVision/ReachInstructionVideos";
            string videoGuid=project.FindFileGuidByProjectPath(videos);
            if(string.IsNullOrEmpty(videoGuid)) videoGuid=project.AddFolderReference(videos,videos,PBXSourceTree.Source);
            project.AddFileToBuild(app,videoGuid);
            SuperVisionVisionOSPostprocessor.RemoveRetiredMeasurementSources(project,root);
            foreach(string path in retiredFiles) {
                Check(!project.ContainsFileByProjectPath(path),"retired PBX reference removed "+path);
                Check(!File.Exists(Path.Combine(root,path)),"retired exported Swift file removed "+path);
            }
            Check(!project.WriteToString().Contains(videoGuid),"retired video folder removed from the app bundle");
            Check(project.ContainsFileByProjectPath(unrelated)&&File.Exists(Path.Combine(root,unrelated)),"same-name user file and reference preserved");
            string first=project.WriteToString();SuperVisionVisionOSPostprocessor.RemoveRetiredMeasurementSources(project,root);
            Check(first==project.WriteToString(),"repeat cleanup is idempotent");
            // A stale file without a PBX reference is also removed; a reference-only
            // stale file does not require physical source to cleanly unregister it.
            const string retired="SuperVision/AppUI/ReachMeasure/ReachRegionView.swift";
            File.WriteAllText(Path.Combine(root,retired),"// orphan");
            SuperVisionVisionOSPostprocessor.RemoveRetiredMeasurementSources(project,root);
            Check(!File.Exists(Path.Combine(root,retired)),"orphaned retired file removed");
            string missing="SuperVision/AppUI/ReachMeasure/TrackingGapSummary.swift";
            string missingGuid=project.AddFile(missing,missing,PBXSourceTree.Source);project.AddFileToBuild(app,missingGuid);
            SuperVisionVisionOSPostprocessor.RemoveRetiredMeasurementSources(project,root);
            Check(!project.WriteToString().Contains(missingGuid),"reference and source-build membership removed when Swift file absent");
            Check(project.WriteToString().Contains(other),"unrelated build membership preserved");
            Debug.Log("REACH EXPORT CLEANUP COMPLETE: "+count+" checks");EditorApplication.Exit(0);
        } catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        finally {if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
#endif
