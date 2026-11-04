using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace NovelForge.Runtime.Tests
{
    public class AudioPresenterSfxTests
    {
        private readonly List<Object> _spawned = new();
        private FakeDeltaTimeSource _time;
        private AudioPresenter _presenter;

        [SetUp]
        public void SetUp()
        {
            var library = ScriptableObject.CreateInstance<AudioLibrary>();
            _spawned.Add(library);
            library.musicTracks = new AudioLibrary.Entry[0];
            library.sfxClips = new[]
            {
                new AudioLibrary.Entry { id = "door", clip = AudioClip.Create("door", 44100, 1, 44100, false) },
            };
            var go = new GameObject("AudioPresenter");
            _spawned.Add(go);
            _presenter = go.AddComponent<AudioPresenter>();
            _presenter.library = library;
            _time = new FakeDeltaTimeSource { DeltaTime = 0f };
            _presenter.TimeSource = _time;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object spawned in _spawned)
                Object.DestroyImmediate(spawned);
            _spawned.Clear();
        }

        private void DestroyFirstVoice()
        {
            System.Collections.IEnumerator routine = _presenter.PlaySfx("door");
            routine.MoveNext();
            Object.DestroyImmediate(_presenter.SfxVoicesForTesting[0].gameObject);
        }

        [Test]
        public void ResetView_WithADestroyedVoice_DoesNotThrow()
        {
            DestroyFirstVoice();

            Assert.DoesNotThrow(() => _presenter.ResetView());
        }

        [Test]
        public void OnDisable_WithADestroyedVoice_DoesNotThrow()
        {
            DestroyFirstVoice();

            Assert.DoesNotThrow(() => _presenter.OnDisable());
        }

        [Test]
        public void PlaySfx_AfterAVoiceWasDestroyed_PlaysOnANewVoice()
        {
            DestroyFirstVoice();
            _presenter.ResetView();

            _presenter.PlaySfx("door").MoveNext();

            Assert.That(_presenter.SfxVoicesForTesting, Has.Count.EqualTo(1));
            Assert.That(_presenter.SfxVoicesForTesting[0] != null);
        }

        // The sound stopped by ResetView may still be running when nobody stopped its coroutine.
        [Test]
        public void ASoundCutOffByResetView_DoesNotFreeTheVoiceOfTheNextSound()
        {
            System.Collections.IEnumerator old = _presenter.PlaySfx("door");
            old.MoveNext();
            _presenter.ResetView();
            _presenter.PlaySfx("door").MoveNext();

            _time.DeltaTime = 10f;
            CoroutineTestUtil.RunToCompletion(old);
            _presenter.PlaySfx("door").MoveNext();

            Assert.That(_presenter.SfxVoicesForTesting, Has.Count.EqualTo(2));
        }

        [Test]
        public void StopSfx_FreesEveryVoice()
        {
            _presenter.PlaySfx("door").MoveNext();

            _presenter.StopSfx();
            _presenter.PlaySfx("door").MoveNext();

            Assert.That(_presenter.SfxVoicesForTesting, Has.Count.EqualTo(1));
        }
    }
}
