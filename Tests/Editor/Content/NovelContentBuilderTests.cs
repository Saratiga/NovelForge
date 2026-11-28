using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class NovelContentBuilderTests
    {
        // A fresh folder per test: re-creating assets at a path deleted moments ago returns stale objects.
        private string _root;
        private NovelSetup _setup;

        private string Art => _root + "/Art";
        private string Audio => _root + "/Audio";
        private string Output => _root + "/Content";

        [SetUp]
        public void SetUp()
        {
            _root = "Assets/NovelForgeContentTest" + System.Guid.NewGuid().ToString("N").Substring(0, 8);
            Directory.CreateDirectory(_root);
            File.WriteAllText(_root + "/" + NovelContentImportRules.MarkerFileName, string.Empty);
            AssetDatabase.Refresh();
            _setup = ScriptableObject.CreateInstance<NovelSetup>();
            AssetDatabase.CreateAsset(_setup, _root + "/Setup.asset");

            Png(Art + "/Characters/vera_neutral.png");
            Png(Art + "/Characters/vera_sad.png");
            Jpg(Art + "/Backgrounds/street.jpg");
            Png(Art + "/Backgrounds/room.png");
            Jpg(Art + "/CG/negative.jpg");
            Wav(Audio + "/Music/tension.wav");
            Wav(Audio + "/Sfx/door.wav");
            AssetDatabase.Refresh();
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(_root);

        private static void Png(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var texture = new Texture2D(4, 4);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static void Jpg(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var texture = new Texture2D(4, 4);
            File.WriteAllBytes(path, texture.EncodeToJPG());
            Object.DestroyImmediate(texture);
        }

        // A tenth of a second of silence, 16 bit mono at 8 kHz.
        private static void Wav(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            const int samples = 800;
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + samples * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(8000);
            writer.Write(16000);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(samples * 2);
            writer.Write(new byte[samples * 2]);
        }

        private void RebuildExpectingNewCharacter(string id)
        {
            LogAssert.Expect(LogType.Warning, new Regex($"new character '{id}'"));
            NovelContentBuilder.Rebuild(_setup);
        }

        [Test]
        public void BuildsCharacterWithItsEmotions()
        {
            RebuildExpectingNewCharacter("vera");

            Assert.That(_setup.characters, Is.Not.Null);
            Assert.That(_setup.characters.TryGetCharacter("vera", out CharacterDefinition vera), Is.True);
            Assert.That(vera.TryGetSprite("sad", out _), Is.True);
            Assert.That(vera.TryGetSprite("neutral", out _), Is.True);
            Assert.That(AssetDatabase.GetAssetPath(vera), Is.EqualTo(Output + "/Characters/vera.asset"));
            Assert.That(AssetDatabase.GetAssetPath(_setup.characters), Is.EqualTo(Output + "/CharacterLibrary.asset"));
        }

        [Test]
        public void CharacterIds_DifferingOnlyInCase_KeepTheLowerCaseOne()
        {
            Png(Art + "/Characters/Vera_angry.png");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("'Vera'.*'vera'.*only in case"));
            LogAssert.Expect(LogType.Warning, new Regex("new character 'vera'"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.characters.characters.Length, Is.EqualTo(1));
            Assert.That(_setup.characters.TryGetCharacter("vera", out CharacterDefinition vera), Is.True);
            Assert.That(vera.TryGetSprite("angry", out _), Is.False);
            Assert.That(vera.TryGetSprite("sad", out _), Is.True);
        }

        // Sorted by character code, Ab and aB have Ac between them. Other emotions, as Windows sees one file otherwise.
        [Test]
        public void CharacterIds_DifferingOnlyInCase_AreFoundWithAnotherIdBetween()
        {
            Png(Art + "/Characters/Ab_x.png");
            Png(Art + "/Characters/Ac_x.png");
            Png(Art + "/Characters/aB_y.png");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("'aB'.*'Ab'.*only in case"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.characters.characters.Select(c => c.Id).Count(id => id.ToLowerInvariant() == "ab"), Is.EqualTo(1));
        }

        [Test]
        public void CharacterId_DifferingFromALibraryDefinitionInCase_IsSkipped()
        {
            RebuildExpectingNewCharacter("vera");
            AssetDatabase.DeleteAsset(Art + "/Characters/vera_neutral.png");
            AssetDatabase.DeleteAsset(Art + "/Characters/vera_sad.png");
            Png(Art + "/Characters/Vera_angry.png");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("'Vera'.*'vera'.*only in case"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.characters.characters.Length, Is.EqualTo(1));
            Assert.That(_setup.characters.characters[0].Id, Is.EqualTo("vera"));
        }

        [Test]
        public void EntryIds_DifferingOnlyInCase_KeepTheLowerCaseOne()
        {
            // Another extension: on Windows one folder cannot hold ROOM.png next to room.png.
            Jpg(Art + "/Backgrounds/ROOM.jpg");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("new character 'vera'"));
            LogAssert.Expect(LogType.Warning, new Regex("'ROOM'.*'room'.*only in case"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.backgrounds.backgrounds.Where(e => e.id.ToLowerInvariant() == "room").Select(e => e.id), Is.EqualTo(new[] { "room" }));
        }

        [Test]
        public void SameNameInTwoFormats_GivesOneEntryAndAWarning()
        {
            Png(Art + "/Backgrounds/street.png");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("new character 'vera'"));
            LogAssert.Expect(LogType.Warning, new Regex("two files.*'street'"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.backgrounds.backgrounds.Count(e => e.id == "street"), Is.EqualTo(1));
        }

        [Test]
        public void IdWithACapital_StaysAndWarns()
        {
            Png(Art + "/Backgrounds/OldHouse.png");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("new character 'vera'"));
            LogAssert.Expect(LogType.Warning, new Regex("'OldHouse'.*capital"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.backgrounds.backgrounds.Any(e => e.id == "OldHouse"), Is.True);
        }

        [Test]
        public void IdWithASpace_StaysAndWarns()
        {
            Png(Art + "/CG/the end.png");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("new character 'vera'"));
            LogAssert.Expect(LogType.Warning, new Regex("'the end'.*space"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.backgrounds.cgs.Any(e => e.id == "the end"), Is.True);
        }

        [TestCase("room", null)]
        [TestCase("room_2", null)]
        [TestCase("Room", "capital")]
        [TestCase("my room", "space")]
        public void ContentNaming_FindsTheProblem(string id, string expected)
        {
            string problem = ContentNaming.IdProblem(id);

            if (expected == null)
                Assert.That(problem, Is.Null);
            else
                Assert.That(problem, Does.Contain(expected));
        }

        [Test]
        public void NewCharacter_TakesItsIdAsItsName()
        {
            RebuildExpectingNewCharacter("vera");

            _setup.characters.TryGetCharacter("vera", out CharacterDefinition vera);
            Assert.That(vera.DisplayName, Is.EqualTo("vera"));
        }

        [Test]
        public void ExistingDefinition_KeepsNameAndColour()
        {
            RebuildExpectingNewCharacter("vera");
            _setup.characters.TryGetCharacter("vera", out CharacterDefinition vera);
            vera.displayName = "Вера";
            vera.nameColor = Color.red;
            EditorUtility.SetDirty(vera);

            NovelContentBuilder.Rebuild(_setup);

            _setup.characters.TryGetCharacter("vera", out CharacterDefinition again);
            Assert.That(again.DisplayName, Is.EqualTo("Вера"));
            Assert.That(again.nameColor, Is.EqualTo(Color.red));
        }

        [Test]
        public void DefinitionWithoutSprites_StaysWithNoPoses()
        {
            RebuildExpectingNewCharacter("vera");
            var narrator = ScriptableObject.CreateInstance<CharacterDefinition>();
            narrator.id = "voice";
            narrator.displayName = "Голос";
            AssetDatabase.CreateAsset(narrator, Output + "/Characters/voice.asset");
            _setup.characters.characters = new[] { _setup.characters.characters[0], narrator };
            EditorUtility.SetDirty(_setup.characters);

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.characters.TryGetCharacter("voice", out CharacterDefinition voice), Is.True);
            Assert.That(voice.DisplayName, Is.EqualTo("Голос"));
            Assert.That(voice.poses, Is.Empty);
        }

        [Test]
        public void BuildsBackgroundAndAudioLibraries()
        {
            RebuildExpectingNewCharacter("vera");

            Assert.That(_setup.backgrounds.TryGetBackgroundSprite("street", out _), Is.True, "jpg");
            Assert.That(_setup.backgrounds.TryGetBackgroundSprite("room", out _), Is.True, "png");
            Assert.That(_setup.backgrounds.TryGetCgSprite("negative", out _), Is.True);
            Assert.That(_setup.audio.TryGetMusicClip("tension", out _), Is.True);
            Assert.That(_setup.audio.TryGetSfxClip("door", out _), Is.True);
        }

        [Test]
        public void Rebuild_CollectsVoiceClips()
        {
            Wav(Audio + "/Voice/greeting.wav");
            AssetDatabase.Refresh();

            RebuildExpectingNewCharacter("vera");

            Assert.That(_setup.audio.voiceClips.Length, Is.EqualTo(1));
            Assert.That(_setup.audio.voiceClips[0].id, Is.EqualTo("greeting"));
        }

        [Test]
        public void Rebuild_BuildsAVoiceLibraryPerLanguageFolderAndWiresIt()
        {
            Wav(Audio + "/Voice/ru/privet.wav");
            _setup.languages = new[] { new LanguageEntry { code = "ru", name = "Русский" } };
            AssetDatabase.Refresh();

            RebuildExpectingNewCharacter("vera");

            var library = AssetDatabase.LoadAssetAtPath<AudioLibrary>(Output + "/VoiceLibrary_ru.asset");
            Assert.That(library, Is.Not.Null);
            Assert.That(library.voiceClips.Length, Is.EqualTo(1));
            Assert.That(library.voiceClips[0].id, Is.EqualTo("privet"));
            Assert.That(_setup.languages[0].voiceLibrary, Is.SameAs(library));
            // The language subfolder does not leak into the default voice list.
            Assert.That(_setup.audio.voiceClips.Length, Is.EqualTo(0));
        }

        [Test]
        public void Rebuild_VoiceFolderMatchingNoLanguage_Warns()
        {
            Wav(Audio + "/Voice/de/hallo.wav");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("new character 'vera'"));
            LogAssert.Expect(LogType.Warning, new Regex("voice folder.*matches no language"));

            NovelContentBuilder.Rebuild(_setup);

            // The library is still built; only the wiring needs a language entry.
            Assert.That(AssetDatabase.LoadAssetAtPath<AudioLibrary>(Output + "/VoiceLibrary_de.asset"), Is.Not.Null);
        }

        [Test]
        public void AudioFormats_AreTheOnesTheSpecNames()
        {
            Assert.That(NovelContentBuilder.AudioExtensions, Is.EquivalentTo(new[] { ".ogg", ".wav", ".mp3" }));
            Assert.That(NovelContentBuilder.ImageExtensions, Is.EquivalentTo(new[] { ".png", ".jpg" }));
        }

        [Test]
        public void Rebuild_KeepsGuidsAndMakesNoDuplicates()
        {
            RebuildExpectingNewCharacter("vera");
            string character = AssetDatabase.AssetPathToGUID(Output + "/Characters/vera.asset");
            string library = AssetDatabase.AssetPathToGUID(Output + "/BackgroundLibrary.asset");

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(AssetDatabase.AssetPathToGUID(Output + "/Characters/vera.asset"), Is.EqualTo(character));
            Assert.That(AssetDatabase.AssetPathToGUID(Output + "/BackgroundLibrary.asset"), Is.EqualTo(library));
            Assert.That(AssetDatabase.FindAssets("vera t:CharacterDefinition", new[] { Output }), Has.Length.EqualTo(1));
        }

        [Test]
        public void Rebuild_UsesLibrariesTheSetupAlreadyNames()
        {
            var own = ScriptableObject.CreateInstance<BackgroundLibrary>();
            AssetDatabase.CreateAsset(own, _root + "/MyBackgrounds.asset");
            _setup.backgrounds = own;

            RebuildExpectingNewCharacter("vera");

            Assert.That(_setup.backgrounds, Is.EqualTo(own));
            Assert.That(own.TryGetBackgroundSprite("street", out _), Is.True);
            Assert.That(File.Exists(Output + "/BackgroundLibrary.asset"), Is.False);
        }

        [Test]
        public void BadFileName_IsSkippedWithAWarning()
        {
            Png(Art + "/Characters/noemotion.png");
            AssetDatabase.Refresh();
            LogAssert.Expect(LogType.Warning, new Regex("'noemotion' is not named"));

            RebuildExpectingNewCharacter("vera");

            Assert.That(_setup.characters.TryGetCharacter("noemotion", out _), Is.False);
        }

        [Test]
        public void RemovedFile_LeavesTheList()
        {
            RebuildExpectingNewCharacter("vera");
            AssetDatabase.DeleteAsset(Art + "/Characters/vera_sad.png");

            NovelContentBuilder.Rebuild(_setup);

            _setup.characters.TryGetCharacter("vera", out CharacterDefinition vera);
            Assert.That(vera.TryGetSprite("sad", out _), Is.False);
            Assert.That(vera.TryGetSprite("neutral", out _), Is.True);
        }

        [Test]
        public void MissingFolder_LeavesTheListAndWarns()
        {
            RebuildExpectingNewCharacter("vera");
            AssetDatabase.MoveAsset(Art + "/CG", Art + "/CG_renamed");
            LogAssert.Expect(LogType.Warning, new Regex("Art/CG' is missing"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.backgrounds.TryGetCgSprite("negative", out _), Is.True);
        }

        [Test]
        public void NoArtAtAll_MakesEmptyLibrariesAndWarnsPerFolder()
        {
            AssetDatabase.DeleteAsset(Art);
            AssetDatabase.DeleteAsset(Audio);
            for (int i = 0; i < 5; i++)
                LogAssert.Expect(LogType.Warning, new Regex("is missing"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.characters, Is.Not.Null);
            Assert.That(_setup.backgrounds, Is.Not.Null);
            Assert.That(_setup.audio, Is.Not.Null);
        }

        [Test]
        public void Rebuild_MakesTheMarkerAndReimportsWhenMissing()
        {
            string marker = _root + "/" + NovelContentImportRules.MarkerFileName;
            File.Delete(marker);
            Png(Art + "/Backgrounds/late.png");
            AssetDatabase.Refresh();
            // Without the marker the rules do not apply: a plain texture.
            Assert.That(((TextureImporter)AssetImporter.GetAtPath(Art + "/Backgrounds/late.png")).textureType, Is.Not.EqualTo(TextureImporterType.Sprite));

            RebuildExpectingNewCharacter("vera");

            Assert.That(File.Exists(marker), Is.True);
            Assert.That(((TextureImporter)AssetImporter.GetAtPath(Art + "/Backgrounds/late.png")).textureType, Is.EqualTo(TextureImporterType.Sprite));
            Assert.That(_setup.backgrounds.TryGetBackgroundSprite("late", out _), Is.True);
        }

        // A marker restored by hand brings no reimport: its files stay plain textures. What was built may not go.
        private void ImportWithoutTheRules(string folder)
        {
            string marker = _root + "/" + NovelContentImportRules.MarkerFileName;
            File.Delete(marker);
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                importer.textureType = TextureImporterType.Default;
                importer.SaveAndReimport();
            }
            File.WriteAllText(marker, string.Empty);
        }

        [Test]
        public void FilesThatDidNotImport_LeaveTheBackgroundList()
        {
            RebuildExpectingNewCharacter("vera");
            ImportWithoutTheRules(Art + "/Backgrounds");
            LogAssert.Expect(LogType.Warning, new Regex("did not import"));
            LogAssert.Expect(LogType.Warning, new Regex("did not import"));
            LogAssert.Expect(LogType.Warning, new Regex("Art/Backgrounds' is left unchanged"));

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.backgrounds.backgrounds.Length, Is.EqualTo(2));
        }

        [Test]
        public void FilesThatDidNotImport_LeaveTheCharacters()
        {
            RebuildExpectingNewCharacter("vera");
            ImportWithoutTheRules(Art + "/Characters");
            LogAssert.Expect(LogType.Warning, new Regex("did not import"));
            LogAssert.Expect(LogType.Warning, new Regex("did not import"));
            LogAssert.Expect(LogType.Warning, new Regex("Art/Characters' is left unchanged"));

            NovelContentBuilder.Rebuild(_setup);

            _setup.characters.TryGetCharacter("vera", out CharacterDefinition vera);
            Assert.That(vera.poses.Length, Is.EqualTo(2));
        }

        [Test]
        public void FileNotImportedYet_IsPickedUp()
        {
            RebuildExpectingNewCharacter("vera");
            Png(Art + "/Backgrounds/fresh.png");

            NovelContentBuilder.Rebuild(_setup);

            Assert.That(_setup.backgrounds.TryGetBackgroundSprite("fresh", out _), Is.True);
        }

        [Test]
        public void UnsavedSetup_LogsOneLine()
        {
            var unsaved = ScriptableObject.CreateInstance<NovelSetup>();
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*not saved"));

            NovelContentBuilder.Rebuild(unsaved);

            Object.DestroyImmediate(unsaved);
        }

        [TestCase("vera_neutral", "vera", "neutral")]
        [TestCase("belozerov_cold_rain", "belozerov", "cold_rain")]
        public void SplitsAtFirstUnderscore(string name, string id, string emotion)
        {
            Assert.That(ContentNaming.TryParseCharacterSprite(name, out string parsedId, out string parsedEmotion), Is.True);
            Assert.That(parsedId, Is.EqualTo(id));
            Assert.That(parsedEmotion, Is.EqualTo(emotion));
        }

        [TestCase("vera")]
        [TestCase("_sad")]
        [TestCase("vera_")]
        public void RejectsNamesWithoutBothParts(string name)
        {
            Assert.That(ContentNaming.TryParseCharacterSprite(name, out _, out _), Is.False);
        }
    }
}
