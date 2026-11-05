using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    public enum ContentFolder { None, Characters, Backgrounds, Cg, Music, Sfx }

    // Import rules for a novel's art and audio, keyed by folder, so new files need no manual setup. They apply under a
    // content root holding the marker file; assets elsewhere in the project are not touched. Unity ignores dot files,
    // and the marker needs no AssetDatabase call, so it is safe to read in a preprocessor.
    public class NovelContentImportRules : AssetPostprocessor
    {
        public const string MarkerFileName = ".novelforge-content";

        private const float PixelsPerUnit = 100f;

        // Bump when the rules change, so Unity reimports the assets they cover.
        public override uint GetVersion() => 2;

        internal static ContentFolder TryGetFolder(string assetPath, Func<string, bool> fileExists)
        {
            if (assetPath == null || !assetPath.StartsWith("Assets/", StringComparison.Ordinal))
                return ContentFolder.None;
            foreach (var (folder, kind) in new[]
            {
                ("/Art/Characters/", ContentFolder.Characters),
                ("/Art/Backgrounds/", ContentFolder.Backgrounds),
                ("/Art/CG/", ContentFolder.Cg),
                ("/Audio/Music/", ContentFolder.Music),
                ("/Audio/Sfx/", ContentFolder.Sfx),
            })
            {
                // Whatever the case: Windows does not tell Art from art, so neither do the rules.
                int at = assetPath.IndexOf(folder, StringComparison.OrdinalIgnoreCase);
                if (at > 0)
                    return fileExists(assetPath.Substring(0, at) + "/" + MarkerFileName) ? kind : ContentFolder.None;
            }
            return ContentFolder.None;
        }

        private static ContentFolder FolderOf(string assetPath)
        {
            // From the project folder, not the working directory.
            string project = Directory.GetParent(Application.dataPath).FullName;
            return TryGetFolder(assetPath, relative => File.Exists(Path.Combine(project, relative)));
        }

        private void OnPreprocessTexture()
        {
            ContentFolder folder = FolderOf(assetPath);
            if (folder != ContentFolder.Characters && folder != ContentFolder.Backgrounds && folder != ContentFolder.Cg)
                return;

            bool isCharacter = folder == ContentFolder.Characters;
            var importer = (TextureImporter)assetImporter;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureType = TextureImporterType.Sprite;
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = PixelsPerUnit;
            settings.spriteAlignment = (int)(isCharacter ? SpriteAlignment.BottomCenter : SpriteAlignment.Center);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.alphaIsTransparency = isCharacter;
            settings.mipmapEnabled = false;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(settings);

            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        private void OnPreprocessAudio()
        {
            ContentFolder folder = FolderOf(assetPath);
            if (folder != ContentFolder.Music && folder != ContentFolder.Sfx)
                return;

            bool isMusic = folder == ContentFolder.Music;
            var importer = (AudioImporter)assetImporter;
            AudioImporterSampleSettings sample = importer.defaultSampleSettings;
            sample.loadType = isMusic ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            sample.compressionFormat = AudioCompressionFormat.Vorbis;
            sample.quality = isMusic ? 0.7f : 0.9f;
            importer.defaultSampleSettings = sample;
            importer.forceToMono = !isMusic;
            // Clips keep the level they were mixed to; Unity's Normalize (no public API) would lift them to full scale.
            var settings = new SerializedObject(importer);
            settings.FindProperty("m_Normalize").boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
