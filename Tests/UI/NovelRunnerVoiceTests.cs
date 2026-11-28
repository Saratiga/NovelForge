using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerVoiceTests
    {
        private GameObject _go;
        private AudioLibrary _defaultVoice;
        private AudioLibrary _russianVoice;

        [SetUp]
        public void SetUp()
        {
            _defaultVoice = ScriptableObject.CreateInstance<AudioLibrary>();
            _defaultVoice.voiceClips = new[]
            {
                new AudioLibrary.Entry { id = "line1", clip = AudioClip.Create("line1", 44100, 1, 44100, false) },
            };
            _russianVoice = ScriptableObject.CreateInstance<AudioLibrary>();
            _russianVoice.voiceClips = new[]
            {
                new AudioLibrary.Entry { id = "line1", clip = AudioClip.Create("line1_ru", 44100, 1, 44100, false) },
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null)
                Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_defaultVoice);
            Object.DestroyImmediate(_russianVoice);
        }

        private NovelRunner CreateRunner(LanguageEntry[] languages)
        {
            _go = new GameObject("NovelRunner");
            var runner = _go.AddComponent<NovelRunner>();
            runner.dialogue = _go.AddComponent<DialoguePresenter>();
            runner.dialogue.dialogueBox = _go.AddComponent<DialogueBoxView>();
            runner.choices = _go.AddComponent<ChoiceView>();
            runner.audio = _go.AddComponent<AudioPresenter>();
            runner.audio.library = _defaultVoice;
            runner.audio.voiceSource = new GameObject("Voice").AddComponent<AudioSource>();
            runner.backgrounds = _go.AddComponent<BackgroundPresenter>();
            runner.ReadLogStorage = new MemoryReadLogStorage();
            runner.SettingsStorage = new MemorySettingsStorage();
            runner.sourceLanguageCode = "en";
            runner.sourceLanguageName = "English";
            runner.languages = languages;
            runner.SystemLanguageCode = () => "en";
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "label start\n> Hi @line1\n";
            runner.script = asset;
            return runner;
        }

        private static LanguageEntry Russian(AudioLibrary voice) => new()
        {
            code = "ru",
            name = "Русский",
            file = new TextAsset("{}"),
            voiceLibrary = voice,
        };

        [Test]
        public void SourceLanguage_KeepsThePresentersLibrary()
        {
            NovelRunner runner = CreateRunner(new[] { Russian(_russianVoice) });
            runner.Prepare();

            Assert.That(runner.audio.PlayLineVoice("line1"), Is.EqualTo(1f).Within(0.01f));
            Assert.That(runner.audio.voiceSource.clip.name, Is.EqualTo("line1"));
        }

        [Test]
        public void LanguageWithAVoiceLibrary_UsesIt()
        {
            NovelRunner runner = CreateRunner(new[] { Russian(_russianVoice) });
            runner.Prepare();

            runner.Languages.Select("ru");

            Assert.That(runner.audio.PlayLineVoice("line1"), Is.EqualTo(1f).Within(0.01f));
            Assert.That(runner.audio.voiceSource.clip.name, Is.EqualTo("line1_ru"));
        }

        [Test]
        public void LanguageWithoutAVoiceLibrary_IsSilent()
        {
            NovelRunner runner = CreateRunner(new[] { Russian(null) });
            runner.Prepare();

            runner.Languages.Select("ru");

            Assert.That(runner.audio.PlayLineVoice("line1"), Is.EqualTo(0f));
        }

        [Test]
        public void BackToTheSource_RestoresTheVoice()
        {
            NovelRunner runner = CreateRunner(new[] { Russian(null) });
            runner.Prepare();
            runner.Languages.Select("ru");

            runner.Languages.Select("en");

            Assert.That(runner.audio.PlayLineVoice("line1"), Is.EqualTo(1f).Within(0.01f));
        }

        [Test]
        public void LanguageChange_StopsThePlayingVoice()
        {
            NovelRunner runner = CreateRunner(new[] { Russian(_russianVoice) });
            runner.Prepare();
            runner.audio.PlayLineVoice("line1");

            runner.Languages.Select("ru");

            Assert.That(runner.audio.voiceSource.clip == null || runner.audio.voiceSource.clip.name == "line1_ru", Is.True,
                "the old language's clip must not play on");
        }

        [Test]
        public void NoLanguagesConfigured_NeverTouchesTheVoiceLibrary()
        {
            NovelRunner runner = CreateRunner(new LanguageEntry[0]);
            runner.Prepare();

            Assert.That(runner.audio.PlayLineVoice("line1"), Is.EqualTo(1f).Within(0.01f));
        }
    }
}
