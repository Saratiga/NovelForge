using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace NovelForge.Editor
{
    // Dynamic TMP font assets from TTF or OTF files: the default TMP font has no Cyrillic.
    public static class NovelFontAssets
    {
        // The asset at the path, or a new one made from the font. Null with no font.
        public static TMP_FontAsset GetOrCreate(Font source, string assetPath)
        {
            if (source == null)
                return null;
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
                return existing;

            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (font == null)
            {
                Debug.LogError($"NovelForge: no font asset could be made from '{source.name}'. Its importer needs Include Font Data on.");
                return null;
            }
            font.name = Path.GetFileNameWithoutExtension(assetPath);
            NovelContentBuilder.EnsureFolder(NovelSetup.FolderOf(assetPath));
            AssetDatabase.CreateAsset(font, assetPath);
            // Inside the asset, so its GUID holds everything scene texts reference.
            font.atlasTextures[0].name = font.name + " Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
            EditorUtility.SetDirty(font);
            return font;
        }
    }
}
