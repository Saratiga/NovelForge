using System.Collections;
using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    // Reload on live frames: the edited line shows, the variables stay, a track already playing is left alone.
    public class ReloadPlayModeTests
    {
        private const string Story = "set n = 7\nmusic rain\n> first\n> second\nend good\n";

        private class Dialogue : IDialoguePresenter
        {
            public readonly List<string> Lines = new();
            public bool Release;

            public IEnumerator ShowLine(string characterId, string text, string emotion, string position, bool alreadyRead, float voiceSeconds)
            {
                Lines.Add(text);
                while (!Release)
                    yield return null;
                Release = false;
            }

            public IEnumerator ShowActor(string characterId, string emotion, string position) { yield break; }
            public IEnumerator HideActor(string position) { yield break; }
            public IEnumerator HideAllActors() { yield break; }
        }

        // A slow replay, so a second reload can arrive in the middle of it.
        private class SlowBackgrounds : IBackgroundPresenter
        {
            public IEnumerator ShowBackground(string backgroundId)
            {
                yield return null;
                yield return null;
            }

            public IEnumerator ShowCg(string cgId) { yield break; }
            public IEnumerator HideCg() { yield break; }
        }

        private GameObject _go;
        private NovelRunner _runner;
        private AudioPresenter _audio;
        private Dialogue _dialogue;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("Runner");
            _runner = _go.AddComponent<NovelRunner>();
            PlayModeStorages.UseMemory(_runner);
            _audio = _go.AddComponent<AudioPresenter>();
            _audio.musicSourceA = _go.AddComponent<AudioSource>();
            _audio.musicSourceB = _go.AddComponent<AudioSource>();
            _audio.musicCrossfadeSeconds = 0f;
            var library = ScriptableObject.CreateInstance<AudioLibrary>();
            library.musicTracks = new[]
            {
                new AudioLibrary.Entry { id = "rain", clip = AudioClip.Create("rain", 44100, 1, 44100, false) },
            };
            library.sfxClips = new AudioLibrary.Entry[0];
            _audio.library = library;
            _runner.audio = _audio;

            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = Story;
            _runner.Prepare(asset);
            _dialogue = new Dialogue();
            _runner.Context.Dialogue = _dialogue;
        }

        [TearDown]
        public void TearDown() => Object.Destroy(_go);

        private static IEnumerator WaitUntil(System.Func<bool> condition)
        {
            for (int frame = 0; frame < 60 && !condition(); frame++)
                yield return null;
            Assert.IsTrue(condition(), "not reached within 60 frames");
        }

        private string LastLine => _dialogue.Lines.Count == 0 ? null : _dialogue.Lines[_dialogue.Lines.Count - 1];

        [UnityTest]
        public IEnumerator TheEditedLineShowsAndVariablesAndMusicStay()
        {
            _runner.Begin();
            yield return WaitUntil(() => LastLine == "first");
            Assert.IsTrue(_audio.IsSteadyOn("rain"));
            AudioSource playing = _audio.musicSourceA.clip != null ? _audio.musicSourceA : _audio.musicSourceB;

            StoryReloadResult result = _runner.Reload(Story.Replace("> first", "> edited"));
            yield return WaitUntil(() => LastLine == "edited");

            Assert.AreEqual(StoryReloadStatus.Reloaded, result.Status);
            Assert.AreEqual(7, _runner.Context.Variables.GetInt("n"));
            Assert.IsTrue(_audio.IsSteadyOn("rain"), "the track was not started again");
            Assert.AreSame(playing.clip, (_audio.musicSourceA.clip != null ? _audio.musicSourceA : _audio.musicSourceB).clip);
            Assert.IsFalse(_runner.FadesAreInstant);
        }

        [UnityTest]
        public IEnumerator ASecondReloadDuringTheReplay_LeavesOneRunAndFadesNormal()
        {
            _runner.Begin();
            yield return WaitUntil(() => LastLine == "first");
            _runner.Context.Backgrounds = new SlowBackgrounds();
            _runner.Context.Scene.Background = "room";

            _runner.Reload(Story.Replace("> first", "> one"));
            Assert.IsTrue(_runner.FadesAreInstant, "the replay is under way");
            _runner.Reload(Story.Replace("> first", "> two"));
            yield return WaitUntil(() => LastLine == "two");

            Assert.IsFalse(_runner.FadesAreInstant);
            CollectionAssert.DoesNotContain(_dialogue.Lines, "one", "the first reload's run was stopped during its replay");
            int shown = _dialogue.Lines.Count;

            _dialogue.Release = true;
            yield return WaitUntil(() => LastLine == "second");
            yield return null;
            yield return null;

            Assert.AreEqual(shown + 1, _dialogue.Lines.Count, "only one run moved on");
        }
    }
}
