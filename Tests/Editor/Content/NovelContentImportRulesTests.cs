using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor.Tests
{
    public class NovelContentImportRulesTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = "Assets/NovelForgeImportTest" + System.Guid.NewGuid().ToString("N").Substring(0, 8);
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(_root);
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        private static string[] Marker(string root) => new[] { root + "/" + NovelContentImportRules.MarkerFileName };

        private static ContentFolder Folder(string path, params string[] markers) =>
            NovelContentImportRules.TryGetFolder(path, p => System.Array.IndexOf(markers, p) >= 0);

        [TestCase("Assets/Game/Art/Characters/a_b.png", ContentFolder.Characters)]
        [TestCase("Assets/Game/Art/Backgrounds/a.jpg", ContentFolder.Backgrounds)]
        [TestCase("Assets/Game/Art/CG/a.jpg", ContentFolder.Cg)]
        [TestCase("Assets/Game/Audio/Music/a.ogg", ContentFolder.Music)]
        [TestCase("Assets/Game/Audio/Sfx/a.wav", ContentFolder.Sfx)]
        [TestCase("Assets/Game/Art/Icon/a.png", ContentFolder.None)]
        [TestCase("Assets/Game/Other/a.png", ContentFolder.None)]
        public void Marked_RootSortsItsFolders(string path, ContentFolder expected)
        {
            Assert.That(Folder(path, Marker("Assets/Game")), Is.EqualTo(expected));
        }

        [TestCase("Assets/Game/art/cg/a.jpg", ContentFolder.Cg)]
        [TestCase("Assets/Game/ART/Characters/a_b.png", ContentFolder.Characters)]
        [TestCase("Assets/Game/audio/music/a.ogg", ContentFolder.Music)]
        public void FolderNames_AreReadWhateverTheirCase(string path, ContentFolder expected)
        {
            Assert.That(Folder(path, Marker("Assets/Game")), Is.EqualTo(expected));
        }

        [Test]
        public void NoMarker_NoRules()
        {
            Assert.That(Folder("Assets/Game/Art/CG/a.jpg"), Is.EqualTo(ContentFolder.None));
        }

        [Test]
        public void MarkerAtAnotherRoot_NoRules()
        {
            Assert.That(Folder("Assets/Game/Art/CG/a.jpg", Marker("Assets/Other")), Is.EqualTo(ContentFolder.None));
        }

        [Test]
        public void NestedRoot_Works()
        {
            Assert.That(Folder("Assets/Samples/Demo/1.0/Art/CG/a.jpg", Marker("Assets/Samples/Demo/1.0")), Is.EqualTo(ContentFolder.Cg));
        }

        [Test]
        public void OutsideAssets_NoRules()
        {
            Assert.That(Folder("Packages/com.game/Art/CG/a.jpg", Marker("Packages/com.game")), Is.EqualTo(ContentFolder.None));
        }

        private string ImportPng(string relative)
        {
            string path = _root + "/" + relative;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var texture = new Texture2D(4, 4);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.Refresh();
            return path;
        }

        [Test]
        public void MarkedCharacter_IsABottomPivotSprite()
        {
            File.WriteAllText(_root + "/" + NovelContentImportRules.MarkerFileName, string.Empty);

            var importer = (TextureImporter)AssetImporter.GetAtPath(ImportPng("Art/Characters/vera_sad.png"));

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
            Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(100f));
            Assert.That(settings.spriteAlignment, Is.EqualTo((int)SpriteAlignment.BottomCenter));
            Assert.That(importer.alphaIsTransparency, Is.True);
            Assert.That(importer.mipmapEnabled, Is.False);
            Assert.That(importer.maxTextureSize, Is.EqualTo(4096));
        }

        [Test]
        public void MarkedBackground_IsACentrePivotSprite()
        {
            File.WriteAllText(_root + "/" + NovelContentImportRules.MarkerFileName, string.Empty);

            var importer = (TextureImporter)AssetImporter.GetAtPath(ImportPng("Art/Backgrounds/room.png"));

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
            Assert.That(settings.spriteAlignment, Is.EqualTo((int)SpriteAlignment.Center));
            Assert.That(importer.alphaIsTransparency, Is.False);
        }

        [Test]
        public void UnmarkedFolder_KeepsUnityDefaults()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(ImportPng("Art/Backgrounds/room.png"));

            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Default));
            Assert.That(importer.mipmapEnabled, Is.True);
        }
    }
}
