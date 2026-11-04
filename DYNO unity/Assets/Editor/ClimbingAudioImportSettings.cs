using UnityEditor;
using UnityEngine;

namespace SuperVision.Editor
{
    // Long loops stream from storage; short interaction cues stay ready for immediate playback.
    public sealed class ClimbingAudioImportSettings : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/ClimbingAudio/"))
                return;

            var importer = (AudioImporter)assetImporter;
            bool isLoop = assetPath.EndsWith("CottageCore.mp3") || assetPath.EndsWith("Forest.mp3");
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = isLoop ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            settings.preloadAudioData = !isLoop;
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = isLoop;
        }
    }
}
