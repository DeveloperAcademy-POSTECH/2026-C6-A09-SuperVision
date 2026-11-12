using System;
using UnityEngine;
using UnityEngine.Rendering;
[ExecuteAlways]
public sealed class DYNOCameraTreeInstances : MonoBehaviour
{
    [Serializable] public struct TreeInstance { public Vector3 position; public float rotationY; public float scale; }
    public Mesh mesh;
    public Material barkMaterial;
    public Material leavesMaterial;
    public TreeInstance[] instances;
    public bool renderInSceneView = true;
    Matrix4x4[] matrices;
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Draw; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Draw; }
    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!isActiveAndEnabled || !camera || !mesh || !barkMaterial || !leavesMaterial || instances == null || !SystemInfo.supportsInstancing) return;
        if (camera.cameraType != CameraType.Game && !(renderInSceneView && camera.cameraType == CameraType.SceneView)) return;
        if (matrices == null || matrices.Length != instances.Length) matrices = new Matrix4x4[instances.Length];
        for (int i=0;i<instances.Length;i++) { var t=instances[i]; matrices[i]=transform.localToWorldMatrix * Matrix4x4.TRS(t.position,Quaternion.Euler(0,t.rotationY,0),Vector3.one*t.scale); }
        for (int start=0;start<matrices.Length;start+=1023) {
            int count=Mathf.Min(1023,matrices.Length-start);
            Matrix4x4[] batch=matrices;
            if (start!=0 || count!=matrices.Length) { batch=new Matrix4x4[count]; Array.Copy(matrices,start,batch,0,count); }
            Graphics.DrawMeshInstanced(mesh,0,barkMaterial,batch,count,null,ShadowCastingMode.On,true,gameObject.layer,camera,LightProbeUsage.Off);
            Graphics.DrawMeshInstanced(mesh,1,leavesMaterial,batch,count,null,ShadowCastingMode.On,true,gameObject.layer,camera,LightProbeUsage.Off);
        }
    }
}
