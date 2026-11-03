using UnityEditor;
using UnityEngine;

namespace SuperVision.Editor
{
    // Ensures the designer-supplied OpenGL normal texture is imported consistently for cliff and hold surfaces.
    public sealed class CliffTextureImportSettings : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            bool isCliffTexture = assetPath.StartsWith("Assets/Resources/CliffTextures/");
            bool isHoldTexture = assetPath.StartsWith("Assets/Resources/HoldTextures/");
            if (!isCliffTexture && !isHoldTexture) return;

            var importer = (TextureImporter)assetImporter;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;

            if (assetPath.EndsWith("_nor_gl_2k.png"))
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.convertToNormalmap = false;
            }
            else
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = assetPath.EndsWith("_diff_2k.jpg");
            }
        }
    }
}
