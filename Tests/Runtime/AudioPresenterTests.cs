using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class AudioPresenterTests
    {
        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                UnityEngine.Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        private AudioPresenter CreatePresenter(AudioLibrary library, FakeDeltaTimeSource time)
        {
            var go = new GameObject("AudioPresenter");
            _spawned.Add(go);
            var presenter = go.AddComponent<AudioPresenter>();
            presenter.library = library;
            presenter.musicSourceA = go.AddComponent<AudioSource>();
            presenter.musicSourceB = go.AddComponent<AudioSource>();
            presenter.musicCrossfadeSeconds = 0.1f;
            presenter.TimeSource = time;
            return presenter;
        }

        private static AudioClip CreateClip(string name) => AudioClip.Create(name, 1000, 1, 44100, false);

        private static AudioLibrary CreateLibrary()
        {
            var library = ScriptableObject.CreateInstance<AudioLibrary>();
            library.musicTracks = Array.Empty<AudioLibrary.Entry>();
            library.sfxClips = Array.Empty<AudioLibrary.Entry>();
            return library;
        }

        [Test]
        public void PlayMusic_FirstCall_CrossfadesFromSilenceToTrackB()
        {
            var clip = CreateClip("theme");
            var library = CreateLibrary();
            library.musicTracks = new[] { new AudioLibrary.Entry { id = "theme_calm", clip = clip } };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 1f });

            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("theme_calm"));

            Assert.AreEqual(clip, presenter.musicSourceB.clip);
            Assert.AreEqual(1f, presenter.musicSourceB.volume);
            Assert.AreEqual(1f, presenter.musicSourceA.volume);
            Assert.IsFalse(presenter.musicSourceA.isPlaying);
        }

        [Test]
        public void PlayMusic_SecondCall_CrossfadesBackToSourceA()
        {
            var library = CreateLibrary();
            var clipA = CreateClip("track_a");
            var clipB = CreateClip("track_b");
            library.musicTracks = new[]
            {
                new AudioLibrary.Entry { id = "track_a", clip = clipA },
                new AudioLibrary.Entry { id = "track_b", clip = clipB },
            };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 1f });

            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("track_a"));
            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("track_b"));

            Assert.AreEqual(clipB, presenter.musicSourceA.clip);
            Assert.AreEqual(1f, presenter.musicSourceA.volume);
            Assert.AreEqual(1f, presenter.musicSourceB.volume);
            Assert.IsFalse(presenter.musicSourceB.isPlaying);
        }

        [Test]
        public void PlayMusic_UnknownTrackId_LogsErrorAndDoesNotThrow()
        {
            var presenter = CreatePresenter(CreateLibrary(), new FakeDeltaTimeSource { DeltaTime = 1f });

            LogAssert.Expect(LogType.Error, "NovelForge: no music clip registered for id 'missing' — skipping.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("missing")));
        }

        [Test]
        public void PlayMusic_MissingMusicSources_LogsErrorAndDoesNotThrow()
        {
            var library = CreateLibrary();
            library.musicTracks = new[] { new AudioLibrary.Entry { id = "theme_calm", clip = CreateClip("theme") } };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 1f });
            presenter.musicSourceB = null;

            LogAssert.Expect(LogType.Error, "NovelForge: AudioPresenter is missing musicSourceA/musicSourceB — skipping music.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("theme_calm")));
        }

        [Test]
        public void PlayMusic_MissingLibrary_LogsErrorAndDoesNotThrow()
        {
            var presenter = CreatePresenter(CreateLibrary(), new FakeDeltaTimeSource { DeltaTime = 1f });
            presenter.library = null;

            LogAssert.Expect(LogType.Error, "NovelForge: AudioPresenter is missing library — skipping music.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("theme_calm")));
        }

        [Test]
        public void PlayMusic_HalfwayThroughFade_ReportsIntermediateVolumes()
        {
            var clip = CreateClip("theme");
            var library = CreateLibrary();
            library.musicTracks = new[] { new AudioLibrary.Entry { id = "theme_calm", clip = clip } };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 0.05f });

            var routine = presenter.PlayMusic("theme_calm");
            routine.MoveNext();

            Assert.AreEqual(0.5f, presenter.musicSourceB.volume, 0.001f);
            Assert.AreEqual(0.5f, presenter.musicSourceA.volume, 0.001f);
        }

        [Test]
        public void PlayMusic_StaleReentrantCall_DoesNotStompNewerState()
        {
            var library = CreateLibrary();
            var clipA = CreateClip("track_a");
            var clipB = CreateClip("track_b");
            library.musicTracks = new[]
            {
                new AudioLibrary.Entry { id = "track_a", clip = clipA },
                new AudioLibrary.Entry { id = "track_b", clip = clipB },
            };
            var time = new FakeDeltaTimeSource { DeltaTime = 1f };
            var presenter = CreatePresenter(library, time);

            // Call 1 completes, flipping active musicSourceA -> musicSourceB.
            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("track_a"));

            // Call 2 starts a B -> A fade but only advances partway, then goes stale
            // (superseded by calls 3 and 4 below) without ever completing.
            var staleRoutine = presenter.PlayMusic("track_b");
            time.DeltaTime = 0f;
            staleRoutine.MoveNext();

            // Call 3 (same direction as call 2, since active hasn't flipped yet) completes,
            // flipping active B -> A.
            time.DeltaTime = 1f;
            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("track_a"));

            // Call 4 is the most recent request: A -> B, and it completes.
            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("track_b"));

            Assert.IsTrue(presenter.musicSourceB.isPlaying);
            Assert.AreEqual(1f, presenter.musicSourceB.volume, 0.001f);

            // Resuming the stale call 2 must not stop/undo call 4's result.
            staleRoutine.MoveNext();

            Assert.IsTrue(presenter.musicSourceB.isPlaying);
            Assert.AreEqual(1f, presenter.musicSourceB.volume, 0.001f);
        }

        private AudioPresenter PresenterWithTracks(FakeDeltaTimeSource time)
        {
            var library = CreateLibrary();
            library.musicTracks = new[]
            {
                new AudioLibrary.Entry { id = "a", clip = CreateClip("a") },
                new AudioLibrary.Entry { id = "b", clip = CreateClip("b") },
            };
            return CreatePresenter(library, time);
        }

        [Test]
        public void IsSteadyOn_TrueOnlyForTheFinishedTrack()
        {
            var presenter = PresenterWithTracks(new FakeDeltaTimeSource { DeltaTime = 1f });
            Assert.IsFalse(presenter.IsSteadyOn("a"), "nothing played yet");

            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("a"));

            Assert.IsTrue(presenter.IsSteadyOn("a"));
            Assert.IsFalse(presenter.IsSteadyOn("b"));
            Assert.IsFalse(presenter.IsSteadyOn(null));
        }

        [Test]
        public void IsSteadyOn_FalseMidCrossfade()
        {
            var presenter = PresenterWithTracks(new FakeDeltaTimeSource { DeltaTime = 0.01f });

            presenter.PlayMusic("a").MoveNext();

            Assert.IsFalse(presenter.IsSteadyOn("a"));
        }

        [Test]
        public void IsSteadyOn_FalseAfterStopAndReset()
        {
            var presenter = PresenterWithTracks(new FakeDeltaTimeSource { DeltaTime = 1f });
            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("a"));
            CoroutineTestUtil.RunToCompletion(presenter.StopMusic());
            Assert.IsFalse(presenter.IsSteadyOn("a"), "after stop");

            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("a"));
            presenter.ResetView();
            Assert.IsFalse(presenter.IsSteadyOn("a"), "after reset");
        }

        [Test]
        public void PlaySfx_PlaysRegisteredClip()
        {
            var clip = CreateClip("door");
            var library = CreateLibrary();
            library.sfxClips = new[] { new AudioLibrary.Entry { id = "door_open", clip = clip } };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 1f });

            CoroutineTestUtil.RunToCompletion(presenter.PlaySfx("door_open"));

            Assert.AreEqual(1, presenter.SfxVoicesForTesting.Count);
            Assert.AreEqual(clip, presenter.SfxVoicesForTesting[0].clip);
        }

        [Test]
        public void PlaySfx_UnknownClipId_LogsErrorAndDoesNotThrow()
        {
            var presenter = CreatePresenter(CreateLibrary(), new FakeDeltaTimeSource { DeltaTime = 1f });

            LogAssert.Expect(LogType.Error, "NovelForge: no sfx clip registered for id 'missing' — skipping.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.PlaySfx("missing")));
        }

        [Test]
        public void PlaySfx_MissingLibrary_LogsErrorAndDoesNotThrow()
        {
            var presenter = CreatePresenter(CreateLibrary(), new FakeDeltaTimeSource { DeltaTime = 1f });
            presenter.library = null;

            LogAssert.Expect(LogType.Error, "NovelForge: AudioPresenter is missing library — skipping sfx.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.PlaySfx("door_open")));
        }

        [Test]
        public void PlaySfx_TwoOverlappingCalls_UseDifferentVoices()
        {
            var library = CreateLibrary();
            var clipA = CreateClip("sfx_a");
            var clipB = CreateClip("sfx_b");
            library.sfxClips = new[]
            {
                new AudioLibrary.Entry { id = "sfx_a", clip = clipA },
                new AudioLibrary.Entry { id = "sfx_b", clip = clipB },
            };
            var time = new FakeDeltaTimeSource { DeltaTime = 0f };
            var presenter = CreatePresenter(library, time);

            var routineA = presenter.PlaySfx("sfx_a");
            var routineB = presenter.PlaySfx("sfx_b");
            routineA.MoveNext();
            routineB.MoveNext();

            Assert.AreEqual(2, presenter.SfxVoicesForTesting.Count);
            Assert.AreEqual(clipA, presenter.SfxVoicesForTesting[0].clip);
            Assert.AreEqual(clipB, presenter.SfxVoicesForTesting[1].clip);

            time.DeltaTime = 1f;
            routineA.MoveNext();
            routineB.MoveNext();
        }

        [Test]
        public void PlaySfx_SequentialCalls_ReuseSameVoiceOnceFreed()
        {
            var library = CreateLibrary();
            var clip = CreateClip("sfx_a");
            library.sfxClips = new[] { new AudioLibrary.Entry { id = "sfx_a", clip = clip } };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 10f });

            CoroutineTestUtil.RunToCompletion(presenter.PlaySfx("sfx_a"));
            CoroutineTestUtil.RunToCompletion(presenter.PlaySfx("sfx_a"));

            Assert.AreEqual(1, presenter.SfxVoicesForTesting.Count);
        }

        private AudioPresenter CreatePresenterPlaying(string trackId, FakeDeltaTimeSource time, out AudioLibrary library)
        {
            library = CreateLibrary();
            library.musicTracks = new[]
            {
                new AudioLibrary.Entry { id = "theme_calm", clip = CreateClip("theme_calm") },
                new AudioLibrary.Entry { id = "theme_dark", clip = CreateClip("theme_dark") },
            };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 1f });
            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic(trackId));
            presenter.TimeSource = time;
            return presenter;
        }

        [Test]
        public void StopMusic_FadesOutThenStops()
        {
            var presenter = CreatePresenterPlaying("theme_calm", new FakeDeltaTimeSource { DeltaTime = 1f }, out _);

            CoroutineTestUtil.RunToCompletion(presenter.StopMusic());

            Assert.IsFalse(presenter.musicSourceA.isPlaying);
            Assert.IsFalse(presenter.musicSourceB.isPlaying);
        }

        [Test]
        public void StopMusic_HalfwayThroughFade_ReportsHalfVolume()
        {
            var presenter = CreatePresenterPlaying("theme_calm", new FakeDeltaTimeSource { DeltaTime = 0.05f }, out _);

            var routine = presenter.StopMusic();
            routine.MoveNext();

            Assert.IsTrue(presenter.musicSourceB.isPlaying);
            Assert.AreEqual(0.5f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void StopMusic_NothingPlaying_FinishesWithoutError()
        {
            var presenter = CreatePresenter(CreateLibrary(), new FakeDeltaTimeSource { DeltaTime = 1f });

            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.StopMusic()));
            Assert.IsFalse(presenter.musicSourceA.isPlaying);
        }

        [Test]
        public void PlayMusic_AfterInterruptedStop_StaleStopDoesNotSilenceNewTrack()
        {
            var time = new FakeDeltaTimeSource { DeltaTime = 0.05f };
            var presenter = CreatePresenterPlaying("theme_calm", time, out _);
            var staleStop = presenter.StopMusic();
            staleStop.MoveNext();

            time.DeltaTime = 1f;
            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("theme_dark"));
            CoroutineTestUtil.RunToCompletion(staleStop);

            Assert.IsTrue(presenter.musicSourceA.isPlaying);
            Assert.AreEqual(1f, presenter.musicSourceA.volume, 0.001f);
        }

        [Test]
        public void PlayMusic_DuringStopFade_DoesNotRaiseFadingTrackVolume()
        {
            var time = new FakeDeltaTimeSource { DeltaTime = 0.05f };
            var presenter = CreatePresenterPlaying("theme_calm", time, out _);
            presenter.StopMusic().MoveNext();

            time.DeltaTime = 0.01f;
            presenter.PlayMusic("theme_dark").MoveNext();

            Assert.LessOrEqual(presenter.musicSourceB.volume, 0.5f + 0.001f);
        }

        [Test]
        public void MusicVolume_AppliesAfterCrossfade()
        {
            var presenter = CreatePresenter(LibraryWith("theme_calm"), new FakeDeltaTimeSource { DeltaTime = 1f });
            presenter.MusicVolume = 0.5f;

            CoroutineTestUtil.RunToCompletion(presenter.PlayMusic("theme_calm"));

            Assert.AreEqual(0.5f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void MusicVolume_HalfwayThroughCrossfade_IsScaled()
        {
            var presenter = CreatePresenter(LibraryWith("theme_calm"), new FakeDeltaTimeSource { DeltaTime = 0.05f });
            presenter.MusicVolume = 0.5f;

            var routine = presenter.PlayMusic("theme_calm");
            routine.MoveNext();

            Assert.AreEqual(0.25f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void MusicVolume_ChangeWhilePlaying_AppliesAtOnce()
        {
            var presenter = CreatePresenterPlaying("theme_calm", new FakeDeltaTimeSource { DeltaTime = 1f }, out _);

            presenter.MusicVolume = 0.25f;

            Assert.AreEqual(0.25f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void VolumeChangeDuringCrossfade_EndsAtNewVolume()
        {
            var time = new FakeDeltaTimeSource { DeltaTime = 0.05f };
            var presenter = CreatePresenter(LibraryWith("theme_calm"), time);
            var routine = presenter.PlayMusic("theme_calm");
            routine.MoveNext();

            presenter.MusicVolume = 0.3f;
            Assert.AreEqual(0.15f, presenter.musicSourceB.volume, 0.001f);
            CoroutineTestUtil.RunToCompletion(routine);

            Assert.AreEqual(0.3f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void VolumeChangeDuringStop_FadeFollowsNewVolume()
        {
            var presenter = CreatePresenterPlaying("theme_calm", new FakeDeltaTimeSource { DeltaTime = 0.05f }, out _);
            var routine = presenter.StopMusic();
            routine.MoveNext();

            presenter.MusicVolume = 0.4f;

            Assert.AreEqual(0.2f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void StopMusic_ResetsToVolumeNotOne()
        {
            var presenter = CreatePresenterPlaying("theme_calm", new FakeDeltaTimeSource { DeltaTime = 1f }, out _);
            presenter.MusicVolume = 0.6f;

            CoroutineTestUtil.RunToCompletion(presenter.StopMusic());

            Assert.AreEqual(0.6f, presenter.musicSourceA.volume, 0.001f);
            Assert.AreEqual(0.6f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void ResetView_KeepsVolume()
        {
            var presenter = CreatePresenterPlaying("theme_calm", new FakeDeltaTimeSource { DeltaTime = 1f }, out _);
            presenter.MusicVolume = 0.6f;

            presenter.ResetView();

            Assert.AreEqual(0.6f, presenter.MusicVolume);
            Assert.AreEqual(0.6f, presenter.musicSourceA.volume, 0.001f);
            Assert.AreEqual(0.6f, presenter.musicSourceB.volume, 0.001f);
        }

        [Test]
        public void Volumes_Clamped()
        {
            var presenter = CreatePresenter(CreateLibrary(), new FakeDeltaTimeSource { DeltaTime = 1f });

            presenter.MusicVolume = 2f;
            presenter.SfxVolume = -1f;

            Assert.AreEqual(1f, presenter.MusicVolume);
            Assert.AreEqual(0f, presenter.SfxVolume);
        }

        [Test]
        public void SfxVolume_AppliesToVoices()
        {
            var library = CreateLibrary();
            library.sfxClips = new[] { new AudioLibrary.Entry { id = "door_open", clip = CreateClip("door") } };
            var presenter = CreatePresenter(library, new FakeDeltaTimeSource { DeltaTime = 0.001f });
            presenter.SfxVolume = 0.4f;

            var routine = presenter.PlaySfx("door_open");
            routine.MoveNext();
            Assert.AreEqual(0.4f, presenter.SfxVoicesForTesting[0].volume, 0.001f);

            presenter.SfxVolume = 0.7f;
            Assert.AreEqual(0.7f, presenter.SfxVoicesForTesting[0].volume, 0.001f);
        }

        private static AudioLibrary LibraryWith(string trackId)
        {
            var library = CreateLibrary();
            library.musicTracks = new[] { new AudioLibrary.Entry { id = trackId, clip = CreateClip(trackId) } };
            return library;
        }
    }
}
