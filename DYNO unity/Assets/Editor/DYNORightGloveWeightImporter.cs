using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEditor;using UnityEngine;
// Preserve the authored small influences which the FBX importer otherwise drops.
public class DYNORightGloveWeightImporter:AssetPostprocessor{
[Serializable]class SkinData{public Vector3[] vertices;public Weight[] weights;public Bone[] bones;}
[Serializable]class Weight{public int[] indices;public float[] weights;}
[Serializable]class Bone{public string name;}
public override uint GetVersion(){return 1;}
void OnPostprocessModel(GameObject model){if(assetPath!="Assets/Models/Hand/DYNO_RightGlove_vpro.fbx")return;var data=JsonUtility.FromJson<SkinData>(File.ReadAllText("Assets/Editor/DYNORightGloveSkinData.json"));var r=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();var mesh=r.sharedMesh;var vs=mesh.vertices;var ws=mesh.boneWeights;var bp=mesh.bindposes;var skin=r.bones.Select((b,i)=>b.localToWorldMatrix*bp[i]).ToArray();var map=data.bones.Select(b=>Array.FindIndex(r.bones,t=>t.name==b.name)).ToArray();if(map.Any(i=>i<0))throw new Exception("Glove bone missing during import");
for(int i=0;i<vs.Length;i++){var w=ws[i];var p=skin[w.boneIndex0].MultiplyPoint3x4(vs[i])*w.weight0+skin[w.boneIndex1].MultiplyPoint3x4(vs[i])*w.weight1+skin[w.boneIndex2].MultiplyPoint3x4(vs[i])*w.weight2+skin[w.boneIndex3].MultiplyPoint3x4(vs[i])*w.weight3;float best=float.PositiveInfinity;int idx=-1;for(int k=0;k<data.vertices.Length;k++){float d=(p-data.vertices[k]).sqrMagnitude;if(d<best){best=d;idx=k;}}if(best>1e-10f)throw new Exception("Glove source geometry changed; update skin data with model");var s=data.weights[idx];ws[i]=new BoneWeight{boneIndex0=map[s.indices[0]],boneIndex1=map[s.indices[1]],boneIndex2=map[s.indices[2]],boneIndex3=map[s.indices[3]],weight0=s.weights[0],weight1=s.weights[1],weight2=s.weights[2],weight3=s.weights[3]};}mesh.boneWeights=ws;
}
}
