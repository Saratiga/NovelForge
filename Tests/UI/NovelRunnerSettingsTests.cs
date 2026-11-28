using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerSettingsTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null)
                Object.DestroyImmediate(_go);
        }

        private NovelRunner CreateRunner(MemorySettingsStorage storage)
        {
            _go = new GameObject("NovelRunner");
            var runner = _go.AddComponent<NovelRunner>();
            runner.dialogue = _go.AddComponent<DialoguePresenter>();
            runner.dialogue.dialogueBox = _go.AddComponent<DialogueBoxView>();
            runner.choices = _go.AddComponent<ChoiceView>();
            runner.audio = _go.AddComponent<AudioPresenter>();
            runner.backgrounds = _go.AddComponent<BackgroundPresenter>();
            runner.ReadLogStorage = new MemoryReadLogStorage();
            runner.SettingsStorage = storage;
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "label start\n> Hi\n";
            runner.script = asset;
            return runner;
        }

        private static MemorySettingsStorage Stored() => new()
        {
            Initial = new SettingsData { TextSpeed = 1f, AutoSpeed = 0f, SkipUnread = true, MusicVolume = 0.5f, SfxVolume = 0.2f, VoiceVolume = 0.4f },
        };

        [Test]
        public void Settings_AvailableBeforePrepare()
        {
            NovelRunner runner = CreateRunner(Stored());

            Assert.That(runner.Settings, Is.Not.Null);
            Assert.That(runner.Settings.MusicVolume, Is.EqualTo(0.5f));
            Assert.That(runner.Playback, Is.Null);
        }

        [Test]
        public void Settings_SameInstanceEveryTime()
        {
            NovelRunner runner = CreateRunner(Stored());

            Assert.That(runner.Settings, Is.SameAs(runner.Settings));
        }

        [Test]
        public void Prepare_AppliesSettings()
        {
            NovelRunner runner = CreateRunner(Stored());

            runner.Prepare();

            DialogueBoxView box = runner.dialogue.dialogueBox;
            Assert.That(box.secondsPerCharacter, Is.EqualTo(0f));
            Assert.That(box.autoDelaySeconds, Is.EqualTo(2f).Within(1e-6f));
            Assert.That(box.autoSecondsPerCharacter, Is.EqualTo(0.08f).Within(1e-6f));
            Assert.That(runner.Reading.SkipUnread, Is.True);
            Assert.That(runner.audio.MusicVolume, Is.EqualTo(0.5f));
            Assert.That(runner.audio.SfxVolume, Is.EqualTo(0.2f));
            Assert.That(runner.audio.VoiceVolume, Is.EqualTo(0.4f));
        }

        [Test]
        public void SettingsChange_AppliesAtOnce()
        {
            NovelRunner runner = CreateRunner(Stored());
            runner.Prepare();

            runner.Settings.MusicVolume = 0.1f;
            runner.Settings.SkipUnread = false;
            runner.Settings.TextSpeed = 0.5f;

            Assert.That(runner.audio.MusicVolume, Is.EqualTo(0.1f));
            Assert.That(runner.Reading.SkipUnread, Is.False);
            Assert.That(runner.dialogue.dialogueBox.secondsPerCharacter, Is.EqualTo(0.02f).Within(1e-6f));
        }

        [Test]
        public void SettingsChange_BeforePrepare_AppliesToAudio()
        {
            NovelRunner runner = CreateRunner(Stored());

            runner.Settings.SfxVolume = 0.9f;

            Assert.That(runner.audio.SfxVolume, Is.EqualTo(0.9f));
        }

        [Test]
        public void SecondPrepare_KeepsSettings()
        {
            NovelRunner runner = CreateRunner(Stored());
            runner.Prepare();

            runner.Prepare();

            Assert.That(runner.Reading.SkipUnread, Is.True);
        }

        [Test]
        public void NewStorage_AfterAccess_LoadsFromIt()
        {
            NovelRunner runner = CreateRunner(Stored());
            NovelSettings first = runner.Settings;
            runner.Prepare();

            runner.SettingsStorage = new MemorySettingsStorage { Initial = new SettingsData { MusicVolume = 0.25f } };

            Assert.That(runner.Settings, Is.Not.SameAs(first));
            Assert.That(runner.Settings.MusicVolume, Is.EqualTo(0.25f));
            Assert.That(runner.audio.MusicVolume, Is.EqualTo(0.25f), "applied at once");
            first.MusicVolume = 0.9f;
            Assert.That(runner.audio.MusicVolume, Is.EqualTo(0.25f), "the old settings no longer drive the runner");
        }

        [Test]
        public void NoDialogueBox_NoErrors()
        {
            NovelRunner runner = CreateRunner(Stored());
            runner.dialogue.dialogueBox = null;
            runner.audio = null;

            runner.Prepare();
            runner.Settings.MusicVolume = 0.3f;

            Assert.That(runner.Reading.SkipUnread, Is.True);
        }
    }
}
