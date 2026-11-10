using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
[InitializeOnLoad]
public static class GlovePanelRepair {
 const string Folder="Assets/Models/Hand/TrackedGlove";
 const string Report="/Users/bibi/Documents/ChatGPT/챌6/glove_v3/panel_repair.txt";
 static GlovePanelRepair(){EditorApplication.delayCall+=Run;}
 static Vector3 Closest(Vector3 p,Vector3 a,Vector3 b,Vector3 c,out Vector3 bary){
  var ab=b-a;var ac=c-a;var ap=p-a;float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);
  if(d1<=0&&d2<=0){bary=new Vector3(1,0,0);return a;}
  var bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);
  if(d3>=0&&d4<=d3){bary=new Vector3(0,1,0);return b;}
  float vc=d1*d4-d3*d2;
  if(vc<=0&&d1>=0&&d3<=0){float v=d1/(d1-d3);bary=new Vector3(1-v,v,0);return a+v*ab;}
  var cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);
  if(d6>=0&&d5<=d6){bary=new Vector3(0,0,1);return c;}
  float vb=d5*d2-d1*d6;
  if(vb<=0&&d2>=0&&d6<=0){float w=d2/(d2-d6);bary=new Vector3(1-w,0,w);return a+w*ac;}
  float va=d3*d6-d5*d4;
  if(va<=0&&(d4-d3)>=0&&(d5-d6)>=0){float w=(d4-d3)/((d4-d3)+(d5-d6));bary=new Vector3(0,1-w,w);return b+w*(c-b);}
  float inv=1/(va+vb+vc);float vv=vb*inv,ww=vc*inv;bary=new Vector3(1-vv-ww,vv,ww);return a+ab*vv+ac*ww;
 }
 static int Nearest(Vector3 p,Vector3[] v,int[] t,out Vector3 hit,out Vector3 bary){
  float best=float.PositiveInfinity;int tri=0;hit=bary=default;
  for(int i=0;i<t.Length;i+=3){var h=Closest(p,v[t[i]],v[t[i+1]],v[t[i+2]],out var b);float d=(h-p).sqrMagnitude;if(d<best){best=d;tri=i;hit=h;bary=b;}}
  return tri;
 }
 static BoneWeight Blend(BoneWeight a,BoneWeight b,BoneWeight c,Vector3 f){
  var d=new Dictionary<int,float>();
  Action<BoneWeight,float> add=(w,k)=>{int[] ids={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] ws={w.weight0,w.weight1,w.weight2,w.weight3};for(int j=0;j<4;j++){if(ws[j]<=0)continue;d[ids[j]]=d.TryGetValue(ids[j],out float old)?old+ws[j]*k:ws[j]*k;}};
  add(a,f.x);add(b,f.y);add(c,f.z);var sorted=d.OrderByDescending(x=>x.Value).Take(4).ToArray();float sum=sorted.Sum(x=>x.Value);var result=new BoneWeight();
  for(int i=0;i<sorted.Length;i++){int id=sorted[i].Key;float w=sorted[i].Value/sum;if(i==0){result.boneIndex0=id;result.weight0=w;}if(i==1){result.boneIndex1=id;result.weight1=w;}if(i==2){result.boneIndex2=id;result.weight2=w;}if(i==3){result.boneIndex3=id;result.weight3=w;}}return result;
 }
 static void Run(){
  if(File.Exists(Report))return;
  if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
  GameObject root=null;
  try{
   File.WriteAllText(Report,"RUNNING\n");
   string path=Folder+"/LeftGlove_Tracked.prefab";AssetDatabase.CopyAsset(path,Folder+"/LeftGlove_BeforePanelRepair.prefab");
   root=PrefabUtility.LoadPrefabContents(path);var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>();var body=skins.Single(x=>x.name.StartsWith("V3 flexible"));
   var bv=body.sharedMesh.vertices;var bn=body.sharedMesh.normals;var bt=body.sharedMesh.triangles;var bw=body.sharedMesh.boneWeights;
   var targets=skins.Where(x=>x.name.StartsWith("Contoured dorsal textile")&&!x.name.Contains("welt") || x.name=="Palm reinforced leather").ToArray();
   foreach(var dst in targets){
    var old=dst.sharedMesh;var mesh=UnityEngine.Object.Instantiate(old);var vertices=mesh.vertices;var normals=mesh.normals;var weights=new BoneWeight[vertices.Length];
    float minOld=float.PositiveInfinity;
    for(int i=0;i<vertices.Length;i++){
     int tri=Nearest(vertices[i],bv,bt,out var hit,out var bar);var n=(bn[bt[tri]]*bar.x+bn[bt[tri+1]]*bar.y+bn[bt[tri+2]]*bar.z).normalized;
     minOld=Mathf.Min(minOld,Vector3.Dot(vertices[i]-hit,n));
     vertices[i]=hit+n*.003f;normals[i]=n;weights[i]=Blend(bw[bt[tri]],bw[bt[tri+1]],bw[bt[tri+2]],bar);
    }
    // Keep the outward skin only: the old inward Solidify layer intersected the glove.
    var kept=new List<int>();var ov=old.vertices;var ot=old.triangles;
    for(int i=0;i<ot.Length;i+=3){int a=ot[i],b=ot[i+1],c=ot[i+2];var face=Vector3.Cross(ov[b]-ov[a],ov[c]-ov[a]);if(Vector3.Dot(face,normals[a]+normals[b]+normals[c])<=0)continue;kept.Add(a);kept.Add(b);kept.Add(c);}
    mesh.vertices=vertices;mesh.normals=normals;mesh.boneWeights=weights;mesh.bindposes=body.sharedMesh.bindposes;mesh.triangles=kept.ToArray();mesh.RecalculateBounds();
    string asset=Folder+"/Fixed_"+dst.name.Replace('.','_')+".asset";AssetDatabase.CreateAsset(mesh,asset);dst.sharedMesh=mesh;dst.bones=body.bones;dst.rootBone=body.rootBone;
    File.AppendAllText(Report,$"{dst.name}: old minimum separation {minOld*1000:F3} mm; rebuilt {kept.Count/3} outward triangles, surface-interpolated weights, 3 mm offset.\n");
   }
   foreach(var r in skins.Where(x=>x.name.Contains("welt")&&(x.name.StartsWith("Contoured dorsal")||x.name.StartsWith("Palm reinforced")))){UnityEngine.Object.DestroyImmediate(r.gameObject);}
   var transforms=root.GetComponentsInChildren<Transform>();var saved=transforms.Select(t=>(t.localPosition,t.localRotation)).ToArray();
   foreach(float angle in new[]{0f,35f,75f}){
    foreach(var t in transforms)if(t.name.Contains("Proximal")||t.name.Contains("Intermediate"))t.localRotation*=Quaternion.Euler(angle,0,0);
    var baked=new Mesh();body.BakeMesh(baked);var v=baked.vertices;var n=baked.normals;
    foreach(var dst in targets){var pm=new Mesh();dst.BakeMesh(pm);var pv=pm.vertices;float min=float.PositiveInfinity;int below=0;var used=dst.sharedMesh.triangles.Distinct();
     foreach(int i in used){int ti=Nearest(pv[i],v,bt,out var hit,out var bar);var normal=(n[bt[ti]]*bar.x+n[bt[ti+1]]*bar.y+n[bt[ti+2]]*bar.z).normalized;float d=Vector3.Dot(pv[i]-hit,normal);min=Mathf.Min(min,d);if(d<0)below++;}
     File.AppendAllText(Report,$"Pose {angle}: {dst.name}, minimum clearance {min*1000:F3} mm, penetrating vertices {below}.\n");UnityEngine.Object.DestroyImmediate(pm);
     if(below>0)throw new Exception("Panel still penetrates in pose test; not publishing.");
    }
    UnityEngine.Object.DestroyImmediate(baked);for(int j=0;j<transforms.Length;j++){transforms[j].localPosition=saved[j].Item1;transforms[j].localRotation=saved[j].Item2;}
   }
   PrefabUtility.SaveAsPrefabAsset(root,Folder+"/LeftGlove_PanelRepairCandidate.prefab");AssetDatabase.SaveAssets();File.AppendAllText(Report,"PASS - saved separate repair candidate. Original tracked prefab unchanged; hardware verification still required.\n");
  }catch(Exception ex){File.AppendAllText(Report,"FAIL\n"+ex);Debug.LogException(ex);}
  finally{if(root)PrefabUtility.UnloadPrefabContents(root);}
 }
}
