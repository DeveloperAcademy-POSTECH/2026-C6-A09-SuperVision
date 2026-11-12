#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Copies the title's actual prefab geometry into a native RealityKit resource.
/// This keeps its visual bounds in the same SwiftUI layout as the title buttons.
/// The prefab and its imported meshes/materials are never changed.
/// </summary>
public static class TitleDioramaExporter
{
    private const string PrefabPath = "Assets/Resources/DioramaMinimap.prefab";

    [Serializable]
    private sealed class Document
    {
        public int version = 1;
        public List<MeshRecord> meshes = new List<MeshRecord>();
    }

    [Serializable]
    private sealed class MeshRecord
    {
        public string name;
        public float[] positions;
        public float[] normals;
        public int[] indices;
        public float[] color;
    }

    public static void Export(string outputPath)
    {
        var prefab = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var document = new Document();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;
                if (renderer == null || !renderer.enabled || mesh == null || mesh.vertexCount == 0)
                    continue;

                // The editor API can read non-readable FBX meshes without changing
                // their importer or enabling Read/Write in the shipped application.
                using (var meshDataArray = MeshUtility.AcquireReadOnlyMeshData(mesh))
                using (var vertices = new NativeArray<Vector3>(mesh.vertexCount, Allocator.Temp))
                using (var normals = new NativeArray<Vector3>(mesh.vertexCount, Allocator.Temp))
                {
                    var data = meshDataArray[0];
                    data.GetVertices(vertices);
                    bool hasNormals = data.HasVertexAttribute(VertexAttribute.Normal);
                    if (hasNormals) data.GetNormals(normals);

                    var transform = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    var normalTransform = transform.inverse.transpose;
                    var positions = new float[vertices.Length * 3];
                    var exportedNormals = new float[vertices.Length * 3];
                    for (int index = 0; index < vertices.Length; index++)
                    {
                        WriteVector(positions, index, ReflectZ(transform.MultiplyPoint3x4(vertices[index])));
                        if (hasNormals)
                            WriteVector(exportedNormals, index,
                                ReflectZ(normalTransform.MultiplyVector(normals[index])).normalized);
                    }

                    var materials = renderer.sharedMaterials;
                    for (int submesh = 0; submesh < data.subMeshCount; submesh++)
                    {
                        var part = data.GetSubMesh(submesh);
                        if (part.indexCount == 0) continue;
                        if (part.topology != MeshTopology.Triangles || part.indexCount % 3 != 0)
                            throw new InvalidOperationException("Title diorama requires triangle meshes: " + filter.name);

                        var indices = ReadIndices(data, part);
                        // Unity and RealityKit use opposite handedness. A mirrored
                        // prefab transform already reverses the winding once.
                        if (transform.determinant >= 0)
                        {
                            for (int index = 0; index < indices.Length; index += 3)
                            {
                                int second = indices[index + 1];
                                indices[index + 1] = indices[index + 2];
                                indices[index + 2] = second;
                            }
                        }
                        foreach (int index in indices)
                            if (index < 0 || index >= vertices.Length)
                                throw new InvalidOperationException("Invalid title diorama vertex index: " + filter.name);

                        Material material = materials.Length == 0 ? null : materials[Math.Min(submesh, materials.Length - 1)];
                        // URP's non-HDR BaseColor property is authored in sRGB.
                        // Send it unchanged to UIColor; .linear/.gamma here would
                        // apply an extra conversion and change the prefab colors.
                        Color color = material == null ? Color.white :
                            material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") :
                            material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                        document.meshes.Add(new MeshRecord {
                            name = filter.name + "/" + submesh,
                            positions = positions,
                            normals = hasNormals ? exportedNormals : CalculateNormals(positions, indices),
                            indices = indices,
                            color = new[] { color.r, color.g, color.b, color.a }
                        });
                    }
                }
            }

            if (document.meshes.Count == 0)
                throw new InvalidOperationException("No visible title diorama geometry found in " + PrefabPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.WriteAllText(outputPath, JsonUtility.ToJson(document));
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefab);
        }
    }

    private static int[] ReadIndices(Mesh.MeshData data, SubMeshDescriptor part)
    {
        var indices = new int[part.indexCount];
        if (data.indexFormat == IndexFormat.UInt16)
        {
            var source = data.GetIndexData<ushort>();
            for (int index = 0; index < indices.Length; index++)
                indices[index] = source[part.indexStart + index] + part.baseVertex;
        }
        else
        {
            var source = data.GetIndexData<int>();
            for (int index = 0; index < indices.Length; index++)
                indices[index] = source[part.indexStart + index] + part.baseVertex;
        }
        return indices;
    }

    private static float[] CalculateNormals(float[] positions, int[] indices)
    {
        var normals = new Vector3[positions.Length / 3];
        for (int index = 0; index < indices.Length; index += 3)
        {
            int a = indices[index], b = indices[index + 1], c = indices[index + 2];
            var normal = Vector3.Cross(ReadVector(positions, b) - ReadVector(positions, a),
                ReadVector(positions, c) - ReadVector(positions, a));
            normals[a] += normal;
            normals[b] += normal;
            normals[c] += normal;
        }
        var result = new float[positions.Length];
        for (int index = 0; index < normals.Length; index++)
            WriteVector(result, index, normals[index].normalized);
        return result;
    }

    private static Vector3 ReflectZ(Vector3 vector) => new Vector3(vector.x, vector.y, -vector.z);
    private static Vector3 ReadVector(float[] values, int index) =>
        new Vector3(values[index * 3], values[index * 3 + 1], values[index * 3 + 2]);

    private static void WriteVector(float[] values, int index, Vector3 vector)
    {
        if (float.IsNaN(vector.x) || float.IsInfinity(vector.x) ||
            float.IsNaN(vector.y) || float.IsInfinity(vector.y) ||
            float.IsNaN(vector.z) || float.IsInfinity(vector.z))
            throw new InvalidOperationException("Non-finite title diorama geometry.");
        values[index * 3] = vector.x;
        values[index * 3 + 1] = vector.y;
        values[index * 3 + 2] = vector.z;
    }
}
#endif
