using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace NovelForge.Runtime.Tests
{
    // Edge cases of settings, progress, the segment hash and volume that no behaviour change has needed a test for.
    public class BacklogEdgeCaseTests
    {
        private static NovelSettings Settings() => NovelSettings.Load(new MemorySettingsStorage());

        [Test]
        public void Settings_Infinity_ClampsToTheEnds()
        {
            NovelSettings settings = Settings();

            settings.MusicVolume = float.PositiveInfinity;
            Assert.That(settings.MusicVolume, Is.EqualTo(1f));

            settings.MusicVolume = float.NegativeInfinity;
            Assert.That(settings.MusicVolume, Is.EqualTo(0f));
        }

        [Test]
        public void Settings_SettingNaN_KeepsTheValueAndRaisesNothing()
        {
            NovelSettings settings = Settings();
            settings.TextSpeed = 0.3f;
            int changes = 0;
            settings.Changed += () => changes++;

            settings.TextSpeed = float.NaN;

            Assert.That(settings.TextSpeed, Is.EqualTo(0.3f));
            Assert.That(changes, Is.EqualTo(0));
        }

        [Test]
        public void Settings_TimingsAtTheEnds_AreNeverNegative()
        {
            NovelSettings settings = Settings();
            settings.TextSpeed = 1f;
            settings.AutoSpeed = 1f;

            Assert.That(settings.SecondsPerCharacter, Is.EqualTo(0f));
            Assert.That(settings.AutoDelaySeconds, Is.EqualTo(0f));
            Assert.That(settings.AutoSecondsPerCharacter, Is.EqualTo(0f));
        }

        [Test]
        public void Settings_WithoutAStorage_SaveDoesNothing()
        {
            NovelSettings settings = NovelSettings.Load(null);
            settings.MusicVolume = 0.2f;

            Assert.DoesNotThrow(() => settings.Save());
        }

        [Test]
        public void Progress_DuplicatesInTheFile_CountOnce()
        {
            var storage = new MemoryProgressStorage
            {
                Initial = new ProgressData { Endings = new List<string> { "good", "good" }, Cgs = new List<string> { "sea", "", "sea" } },
            };

            var progress = new PlayerProgress(storage);

            Assert.That(progress.Endings, Has.Count.EqualTo(1));
            Assert.That(progress.SeenCgs, Has.Count.EqualTo(1));
        }

        [Test]
        public void Progress_WithoutAStorage_StillRemembers()
        {
            var progress = new PlayerProgress(null);

            progress.MarkEnding("good");

            Assert.That(progress.HasEnding("good"), Is.True);
        }

        [Test]
        public void Progress_ARepeatedMark_RaisesNothing()
        {
            var progress = new PlayerProgress(new MemoryProgressStorage());
            progress.MarkCg("sea");
            int changes = 0;
            progress.Changed += () => changes++;

            progress.MarkCg("sea");

            Assert.That(changes, Is.EqualTo(0));
        }

        private static string Hash(string source, string label, int offset) =>
            new ScriptCompiler().Compile(source).SegmentHash(new ScriptPosition { Label = label, Offset = offset });

        [TestCase("start", -1)]
        [TestCase("missing", 0)]
        [TestCase("start", 99)]
        [TestCase(null, NovelScript.FinishedOffset)]
        public void Hash_APlaceTheScriptDoesNotHave_IsNull(string label, int offset) =>
            Assert.That(Hash("label start\n> One\nlabel other\n> Two\n", label, offset), Is.Null);

        [Test]
        public void Hash_BeforeTheFirstLabel_EndsAtThatLabel()
        {
            Assert.That(Hash("> One\nlabel start\n> Two\n", null, 0), Is.Not.Null);
            Assert.That(Hash("> One\nlabel start\n> Two\n", null, 1), Is.Null);
        }

        [Test]
        public void Hash_TheSameTextUnderAnotherLabel_IsTheSame()
        {
            Assert.That(Hash("label a\n> One\n", "a", 0), Is.EqualTo(Hash("label b\n> One\n", "b", 0)));
        }

        [Test]
        public void Volume_OutOfRange_IsClamped()
        {
            var go = new GameObject("Audio");
            try
            {
                var presenter = go.AddComponent<AudioPresenter>();

                presenter.MusicVolume = 3f;
                presenter.SfxVolume = -1f;

                Assert.That(presenter.MusicVolume, Is.EqualTo(1f));
                Assert.That(presenter.SfxVolume, Is.EqualTo(0f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Volume_ANewVoice_TakesTheSfxVolume()
        {
            var go = new GameObject("Audio");
            try
            {
                var presenter = go.AddComponent<AudioPresenter>();
                var library = ScriptableObject.CreateInstance<AudioLibrary>();
                library.musicTracks = new AudioLibrary.Entry[0];
                library.sfxClips = new[] { new AudioLibrary.Entry { id = "door", clip = AudioClip.Create("door", 44100, 1, 44100, false) } };
                presenter.library = library;
                presenter.TimeSource = new FakeDeltaTimeSource { DeltaTime = 0f };
                presenter.SfxVolume = 0.25f;

                presenter.PlaySfx("door").MoveNext();

                Assert.That(presenter.SfxVoicesForTesting[0].volume, Is.EqualTo(0.25f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
