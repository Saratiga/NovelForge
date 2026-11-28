using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class AudioPresenterVoiceTests
    {
        private readonly List<Object> _spawned = new();
        private AudioPresenter _presenter;
        private AudioLibrary _library;

        private static AudioClip Clip(string name, int samples)
        {
            return AudioClip.Create(name, samples, 1, 44100, false);
        }

        [SetUp]
        public void SetUp()
        {
            _library = ScriptableObject.CreateInstance<AudioLibrary>();
            _spawned.Add(_library);
            var oneSecond = Clip("greeting", 44100);
            var twoSeconds = Clip("farewell", 88200);
            _spawned.Add(oneSecond);
            _spawned.Add(twoSeconds);
            _library.voiceClips = new[]
            {
                new AudioLibrary.Entry { id = "greeting", clip = oneSecond },
                new AudioLibrary.Entry { id = "farewell", clip = twoSeconds },
            };
            var go = new GameObject("AudioPresenter");
            _spawned.Add(go);
            _presenter = go.AddComponent<AudioPresenter>();
            _presenter.library = _library;
            _presenter.voiceSource = new GameObject("Voice").AddComponent<AudioSource>();
            _spawned.Add(_presenter.voiceSource.gameObject);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object spawned in _spawned)
                Object.DestroyImmediate(spawned);
            _spawned.Clear();
        }

        [Test]
        public void PlayLineVoice_PlaysTheClipAndReturnsItsLength()
        {
            float seconds = _presenter.PlayLineVoice("greeting");

            Assert.That(seconds, Is.EqualTo(1f).Within(0.01f));
            Assert.That(_presenter.voiceSource.clip, Is.Not.Null);
            Assert.That(_presenter.voiceSource.clip.name, Is.EqualTo("greeting"));
        }

        [Test]
        public void PlayLineVoice_UnknownId_IsSilenceAndZero()
        {
            float seconds = _presenter.PlayLineVoice("nope");

            Assert.That(seconds, Is.EqualTo(0f));
            Assert.That(_presenter.voiceSource.clip, Is.Null);
        }

        [Test]
        public void PlayLineVoice_WithoutAClip_LeavesACommandVoicePlaying()
        {
            _presenter.PlayVoice("greeting");

            Assert.That(_presenter.PlayLineVoice("nope"), Is.EqualTo(0f));
            Assert.That(_presenter.voiceSource.clip, Is.Not.Null, "an unvoiced line must not cut a command voice");
        }

        [Test]
        public void PlayLineVoice_ReplacesThePlayingVoice()
        {
            _presenter.PlayLineVoice("greeting");

            _presenter.PlayLineVoice("farewell");

            Assert.That(_presenter.voiceSource.clip.name, Is.EqualTo("farewell"));
        }

        [Test]
        public void StopLineVoice_EndsALineVoice()
        {
            _presenter.PlayLineVoice("greeting");

            _presenter.StopLineVoice();

            Assert.That(_presenter.voiceSource.clip, Is.Null);
        }

        [Test]
        public void StopLineVoice_KeepsACommandVoice()
        {
            _presenter.PlayVoice("greeting");

            _presenter.StopLineVoice();

            Assert.That(_presenter.voiceSource.clip, Is.Not.Null);
        }

        [Test]
        public void PlayLineVoice_EndsACommandVoice()
        {
            _presenter.PlayVoice("greeting");

            _presenter.PlayLineVoice("farewell");

            Assert.That(_presenter.voiceSource.clip.name, Is.EqualTo("farewell"));
        }

        [Test]
        public void VoiceVolume_AppliesAtOnce()
        {
            _presenter.PlayLineVoice("greeting");

            _presenter.VoiceVolume = 0.3f;

            Assert.That(_presenter.voiceSource.volume, Is.EqualTo(0.3f).Within(1e-6f));
        }

        [Test]
        public void VoiceLibraryOverride_SwitchesTheLookup()
        {
            var other = ScriptableObject.CreateInstance<AudioLibrary>();
            _spawned.Add(other);
            var clip = Clip("privet", 44100);
            _spawned.Add(clip);
            other.voiceClips = new[] { new AudioLibrary.Entry { id = "privet", clip = clip } };

            _presenter.SetVoiceLibraryOverride(other);

            Assert.That(_presenter.PlayLineVoice("greeting"), Is.EqualTo(0f), "the default library no longer answers");
            Assert.That(_presenter.PlayLineVoice("privet"), Is.EqualTo(1f).Within(0.01f));
        }

        [Test]
        public void NullVoiceLibraryOverride_IsSilence()
        {
            _presenter.SetVoiceLibraryOverride(null);

            Assert.That(_presenter.PlayLineVoice("greeting"), Is.EqualTo(0f));
        }

        [Test]
        public void ClearVoiceLibraryOverride_RestoresTheDefault()
        {
            _presenter.SetVoiceLibraryOverride(null);

            _presenter.ClearVoiceLibraryOverride();

            Assert.That(_presenter.PlayLineVoice("greeting"), Is.EqualTo(1f).Within(0.01f));
        }

        [Test]
        public void MissingVoiceSource_LogsAndReturnsZero()
        {
            Object.DestroyImmediate(_presenter.voiceSource.gameObject);

            LogAssert.Expect(LogType.Error, "NovelForge: AudioPresenter is missing voiceSource — skipping voice.");
            Assert.That(_presenter.PlayLineVoice("greeting"), Is.EqualTo(0f));
        }

        [Test]
        public void ResetView_StopsTheVoice()
        {
            _presenter.PlayLineVoice("greeting");

            _presenter.ResetView();

            Assert.That(_presenter.voiceSource.clip, Is.Null);
        }
    }
}
