using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class GloveDeviceBuild {
 const string Log="/Users/bibi/Documents/ChatGPT/챌6/glove_v3/device_build.txt";
 
 static void Run(){
  if(SessionState.GetBool("DYNO.GloveDeviceBuild.V1",false))return;
  if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
  SessionState.SetBool("DYNO.GloveDeviceBuild.V1",true);
  if(File.Exists(Log))return;
  try {
   File.WriteAllText(Log,"BUILDING\n"+DateTime.Now+"\n");
   var scenes=EditorBuildSettings.scenes.Where(x=>x.enabled).Select(x=>x.path).ToArray();
   if(scenes.Length==0)throw new Exception("No enabled scenes.");
   var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=scenes,locationPathName="/Users/bibi/Documents/ChatGPT/챌6/glove_v3/VisionOSBuild",target=BuildTarget.VisionOS,options=BuildOptions.Development});
   File.AppendAllText(Log,report.summary.result+"\nErrors: "+report.summary.totalErrors+"\nDuration: "+report.summary.totalTime+"\n");
   foreach(var step in report.steps)foreach(var msg in step.messages)if(msg.type==LogType.Error||msg.type==LogType.Exception)File.AppendAllText(Log,msg.content+"\n");
  }catch(Exception ex){File.AppendAllText(Log,"FAILED\n"+ex);Debug.LogException(ex);}
 }
}
