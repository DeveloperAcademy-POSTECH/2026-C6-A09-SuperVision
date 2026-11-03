#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SuperVision.EditorTools
{
    public static class HemisphereEnvironmentBuilder
    {
        private const string SkyboxMaterialPath = "Assets/Environment360/M_Meadow2_360.mat";
        private const string GroundBasePath = "Assets/Materials/texture/grass_ground/grass_ground_green_variant.png";
        private const string GroundNormalPath = "Assets/Materials/texture/grass_ground/grass_ground_nor_gl_2k.png";
        private const string FloorMeshPath = "Assets/Environment360/Meshes/ForestSlope_FlatFloor.asset";
        private const string FloorMaterialPath = "Assets/Environment360/Materials/M_ForestSlope_FlatFloor.mat";
        private const string RootName = "Environment360_Hemisphere";

        [MenuItem("SuperVision/Environment 360/Build 360 Sky + Flat Floor")]
        public static string Build()
        {
            if (SceneManager.GetActiveScene().path != "Assets/Scenes/Lv_Background_360_Test.unity")
                throw new InvalidOperationException("Open Lv_Background_360_Test before building the environment.");

            var skyboxMaterial = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
            var groundBase = AssetDatabase.LoadAssetAtPath<Texture2D>(GroundBasePath);
            var groundNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(GroundNormalPath);
            if (skyboxMaterial == null || groundBase == null || groundNormal == null)
                throw new InvalidOperationException("One or more environment assets are missing.");

            const float radius = 350f;
            var floorMesh = CreateOrUpdateFloorMesh(radius, 192, 48, 3.5f);
            var floorMaterial = CreateOrUpdateGroundMaterial(groundBase, groundNormal);

            var previousRoot = FindSceneObject(RootName);
            if (previousRoot != null)
                UnityEngine.Object.DestroyImmediate(previousRoot);

            var root = new GameObject(RootName);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            CreateMeshObject("Flat_Forest_Ground", root.transform, floorMesh, floorMaterial);

            RenderSettings.skybox = skyboxMaterial;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = false;
            DynamicGI.UpdateEnvironment();

            var camera = Camera.main;
            if (camera == null)
                camera = UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.backgroundColor = Color.black;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "Restored 8K 360 skybox and added a 350m flat tiled PBR forest floor";
        }

        private static Mesh CreateOrUpdateFloorMesh(float radius, int segments, int rings, float tileSize)
        {
            var vertices = new List<Vector3>((segments + 1) * (rings + 1));
            var uvs = new List<Vector2>((segments + 1) * (rings + 1));
            var triangles = new List<int>(segments * rings * 6);

            for (int r = 0; r <= rings; r++)
            {
                float distance = radius * r / (float)rings;
                for (int s = 0; s <= segments; s++)
                {
                    float theta = (s / (float)segments - 0.5f) * Mathf.PI * 2f;
                    float x = Mathf.Sin(theta) * distance;
                    float z = Mathf.Cos(theta) * distance;
                    vertices.Add(new Vector3(x, 0f, z));
                    uvs.Add(new Vector2(x / tileSize, z / tileSize));
                }
            }

            int stride = segments + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int a = r * stride + s;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(FloorMeshPath);
            if (mesh == null)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, FloorMeshPath);
            }
            else mesh.Clear();

            mesh.name = "ForestSlope_LargeFlatTiledGround";
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static Material CreateOrUpdateGroundMaterial(Texture2D baseMap, Texture2D normalMap)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader was not found.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(FloorMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, FloorMaterialPath);
            }

            material.shader = shader;
            material.SetTexture("_BaseMap", baseMap);
            material.SetTexture("_BumpMap", normalMap);
            material.SetColor("_BaseColor", new Color(0.90f, 0.90f, 0.90f, 1f));
            material.SetFloat("_BumpScale", 0.65f);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.14f);
            material.EnableKeyword("_NORMALMAP");
            material.renderQueue = (int)RenderQueue.Geometry;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void CreateMeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var gameObject = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            gameObject.transform.SetParent(parent, false);
            gameObject.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = gameObject.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private static GameObject FindSceneObject(string objectName)
        {
            foreach (var gameObject in Resources.FindObjectsOfTypeAll<GameObject>())
                if (gameObject.name == objectName && gameObject.scene == SceneManager.GetActiveScene())
                    return gameObject;
            return null;
        }
    }
}
#endif
