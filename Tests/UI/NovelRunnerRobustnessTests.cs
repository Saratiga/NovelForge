using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerRobustnessTests
    {
        private GameObject _go;
        private GameObject _audioGo;
        private NovelRunner _runner;
        private MemorySettingsStorage _settings;

        private class EndlessTiming : ITimingPresenter
        {
            public IEnumerator Wait(float seconds)
            {
                while (true)
                    yield return null;
            }
        }

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("NovelRunner");
            _audioGo = new GameObject("Audio");
            _runner = _go.AddComponent<NovelRunner>();
            _settings = new MemorySettingsStorage();
            _runner.ReadLogStorage = new MemoryReadLogStorage();
            _runner.SettingsStorage = _settings;
            _runner.ProgressStorage = new MemoryProgressStorage();
            _runner.audio = _audioGo.AddComponent<AudioPresenter>();
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "label start\nwait 1\n> line\n";
            _runner.script = asset;
            _runner.Timing = new EndlessTiming();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_audioGo);
        }

        [Test]
        public void SettingTheSameSettingsStorage_KeepsUnsavedChanges()
        {
            NovelSettings loaded = _runner.Settings;
            loaded.MusicVolume = 0.1f;

            _runner.SettingsStorage = _settings;

            Assert.That(_runner.Settings, Is.SameAs(loaded));
            Assert.That(_runner.Settings.MusicVolume, Is.EqualTo(0.1f));
        }

        [Test]
        public void ADestroyedRunner_NoLongerFollowsTheSettings()
        {
            NovelSettings settings = _runner.Settings;
            settings.MusicVolume = 0.5f;

            _runner.OnDestroy();
            settings.MusicVolume = 0.2f;

            Assert.That(_runner.audio.MusicVolume, Is.EqualTo(0.5f));
        }

        [Test]
        public void DisablingTheRunnerMidStory_EndsTheRun()
        {
            _runner.Prepare();
            _runner.Begin();
            Assert.That(_runner.IsRunning, Is.True);

            _runner.OnDisable();

            Assert.That(_runner.IsRunning, Is.False);
        }

        [Test]
        public void BeginTwice_RefusesTheSecondPass()
        {
            _runner.Prepare();
            _runner.Begin();

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*already running"));
            _runner.Begin();

            Assert.That(_runner.IsRunning, Is.True);
        }

        [Test]
        public void BeginAfterTheRunWasStopped_IsAllowed()
        {
            _runner.Prepare();
            _runner.Begin();
            _runner.Stop();

            _runner.Begin();

            Assert.That(_runner.IsRunning, Is.True);
        }

        [Test]
        public void Reload_DuringASound_StopsItAndFreesTheVoice_WhenTheMusicStaysOn()
        {
            var library = ScriptableObject.CreateInstance<AudioLibrary>();
            library.musicTracks = new[] { new AudioLibrary.Entry { id = "theme", clip = AudioClip.Create("theme", 44100, 1, 44100, false) } };
            library.sfxClips = new[] { new AudioLibrary.Entry { id = "door", clip = AudioClip.Create("door", 44100, 1, 44100, false) } };
            AudioPresenter audio = _runner.audio;
            audio.library = library;
            audio.musicSourceA = _audioGo.AddComponent<AudioSource>();
            audio.musicSourceB = _audioGo.AddComponent<AudioSource>();
            audio.musicCrossfadeSeconds = 0.1f;
            _runner.Prepare();
            _runner.Begin();
            audio.TimeSource = new FakeDeltaTimeSource { DeltaTime = 1f };
            CoroutineTestUtil.RunToCompletion(audio.PlayMusic("theme"));
            _runner.Context.Scene.Music = "theme";
            audio.TimeSource = new FakeDeltaTimeSource { DeltaTime = 0f };
            audio.PlaySfx("door").MoveNext();

            StoryReloadResult result = _runner.Reload("label start\nwait 1\n> edited\n");

            Assert.That(result.Status, Is.EqualTo(StoryReloadStatus.Reloaded));
            Assert.That(audio.IsSteadyOn("theme"), Is.True);
            audio.PlaySfx("door").MoveNext();
            Assert.That(audio.SfxVoicesForTesting, Has.Count.EqualTo(1));
        }
    }
}
