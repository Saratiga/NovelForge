using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using TMPro;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerRollbackTests
    {
        private const string Story =
            "label start\n" +
            "> one\n" +
            "set x = 1\n" +
            "bg park\n" +
            "> two\n" +
            "> three\n" +
            "end good\n";

        private GameObject _go;
        private GameObject _audioGo;
        private NovelRunner _runner;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("NovelRunner");
            _runner = _go.AddComponent<NovelRunner>();
            _runner.dialogue = _go.AddComponent<DialoguePresenter>();
            var box = _go.AddComponent<DialogueBoxView>();
            box.nameText = Child("Name").AddComponent<TextMeshProUGUI>();
            box.bodyText = Child("Body").AddComponent<TextMeshProUGUI>();
            box.AdvanceInput = new FakeAdvanceInputSource();
            _runner.dialogue.dialogueBox = box;
            _runner.ReadLogStorage = new MemoryReadLogStorage();
            _runner.SettingsStorage = new MemorySettingsStorage();
            _runner.ProgressStorage = new MemoryProgressStorage();
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = Story;
            _runner.script = asset;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            if (_audioGo != null)
                Object.DestroyImmediate(_audioGo);
        }

        private GameObject Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_go.transform);
            return go;
        }

        // Prepares, starts the run and steps it to its first rest point the way a frame does: the line
        // "one" shows and its capture lands in the buffer. EditMode's coroutine engine stops at the
        // first nested yield, so the run is driven here by hand.
        private void BeginAtTheFirstLine()
        {
            _runner.Prepare();
            StepToTheFirstSuspension(_runner.RunAndNotify());
        }

        // Follows the yielded chain down to the first real frame wait, resuming a parent whose nested
        // routine finishes — what Unity's coroutine engine does within one frame.
        private static void StepToTheFirstSuspension(IEnumerator chain)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(chain);
            while (stack.Count > 0)
            {
                IEnumerator current = stack.Peek();
                if (!current.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                if (current.Current is IEnumerator nested)
                {
                    stack.Push(nested);
                    continue;
                }
                // A real wait (the line on screen): the frame ends with the chain suspended here.
                return;
            }
        }

        // Moves the run to another command and captures it, standing in for the steps EditMode
        // coroutines do not take.
        private void RestAt(int pointerIndex)
        {
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = pointerIndex, CallStack = new int[0] });
            _runner.Context.OnRestPoint?.Invoke();
        }

        private AudioPresenter UseAudio()
        {
            _audioGo = new GameObject("Audio");
            var library = ScriptableObject.CreateInstance<AudioLibrary>();
            library.musicTracks = new[]
            {
                new AudioLibrary.Entry { id = "theme", clip = AudioClip.Create("theme", 44100, 1, 44100, false) },
                new AudioLibrary.Entry { id = "battle", clip = AudioClip.Create("battle", 44100, 1, 44100, false) },
            };
            library.sfxClips = new[] { new AudioLibrary.Entry { id = "door", clip = AudioClip.Create("door", 44100, 1, 44100, false) } };
            library.voiceClips = new[] { new AudioLibrary.Entry { id = "v", clip = AudioClip.Create("v", 44100, 1, 44100, false) } };
            var audio = _audioGo.AddComponent<AudioPresenter>();
            audio.library = library;
            audio.musicSourceA = _audioGo.AddComponent<AudioSource>();
            audio.musicSourceB = _audioGo.AddComponent<AudioSource>();
            audio.voiceSource = _audioGo.AddComponent<AudioSource>();
            audio.musicCrossfadeSeconds = 0.1f;
            _runner.audio = audio;
            return audio;
        }

        // Leaves the run at "two" with a steady "theme" playing, an sfx sounding and a line voice on,
        // then moves the pointer one command past without resting there.
        private AudioPresenter MovePastASteadyTrack(string trackInTheRecord)
        {
            AudioPresenter audio = UseAudio();
            BeginAtTheFirstLine();
            audio.TimeSource = new FakeDeltaTimeSource { DeltaTime = 1f };
            CoroutineTestUtil.RunToCompletion(audio.PlayMusic("theme"));
            _runner.Context.Scene.Music = trackInTheRecord;
            int secondLine = _runner.Playback.CurrentIndex + 3;
            RestAt(secondLine);
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = secondLine + 1, CallStack = new int[0] });
            audio.TimeSource = new FakeDeltaTimeSource { DeltaTime = 0f };
            audio.PlaySfx("door").MoveNext();
            Assert.That(audio.PlayLineVoice("v"), Is.EqualTo(1f).Within(0.01f));
            return audio;
        }

        [Test]
        public void Rollback_NotRunning_IsFalse()
        {
            _runner.Prepare();

            Assert.That(_runner.Rollback(), Is.False);
            Assert.That(_runner.CanRollback, Is.False);
        }

        [Test]
        public void Rollback_RestingAtTheFirstLine_IsFalse()
        {
            BeginAtTheFirstLine();
            int firstLine = _runner.Playback.CurrentIndex;

            Assert.That(_runner.Rollback(), Is.False);
            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(firstLine), "nothing moved");
        }

        [Test]
        public void Rollback_RestoresVariablesSceneHistoryAndPointer()
        {
            BeginAtTheFirstLine();
            int firstLine = _runner.Playback.CurrentIndex;
            int historyAtFirstLine = _runner.Context.Reading.History.Count;
            Assert.That(_runner.CanRollback, Is.False, "the first capture is the only record");
            // stand in for running "set x = 1", "bg park" and resting at "two":
            _runner.Context.Variables.Set("x", 1d);
            _runner.Context.Scene.Background = "park";
            _runner.Context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "one" });
            RestAt(firstLine + 3);

            Assert.That(_runner.Rollback(), Is.True);

            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(firstLine));
            Assert.That(_runner.Context.Variables.TryGet("x", out _), Is.False);
            Assert.That(_runner.Context.Scene.Background, Is.Null);
            Assert.That(_runner.Context.Reading.History.Count, Is.EqualTo(historyAtFirstLine));
            Assert.That(_runner.IsRunning, Is.True, "the restart goes on playing");
        }

        [Test]
        public void Rollback_MovedPastTheTop_ReshowsIt()
        {
            BeginAtTheFirstLine();
            int firstLine = _runner.Playback.CurrentIndex;
            RestAt(firstLine + 3); // resting at "two", captured
            // the story moved on without resting yet (a wait, a fade):
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = firstLine + 4, CallStack = new int[0] });

            Assert.That(_runner.Rollback(), Is.True);
            // EditMode does not run the restarted story: its re-shown "two" rests here.
            RestAt(_runner.Playback.CurrentIndex);

            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(firstLine + 3));
            Assert.That(_runner.CanRollback, Is.True, "the next back goes further, to the first line");
        }

        [Test]
        public void Rollback_DuringSkip_StopsTheSkip()
        {
            BeginAtTheFirstLine();
            RestAt(_runner.Playback.CurrentIndex + 3);
            _runner.Context.Reading.Mode = ReadingMode.Skip;

            _runner.Rollback();

            Assert.That(_runner.Context.Reading.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void Rollback_KeepsASteadyMusicTrack()
        {
            AudioPresenter audio = MovePastASteadyTrack("theme");

            Assert.That(_runner.Rollback(), Is.True);

            Assert.That(audio.IsSteadyOn("theme"), Is.True, "the same track plays on");
            Assert.That(audio.SfxVoicesForTesting, Has.None.Matches<AudioSource>(source => source.isPlaying), "sound effects stop");
            Assert.That(audio.voiceSource.clip, Is.Null, "the line's voice stops");
        }

        [Test]
        public void Rollback_OtherMusic_ResetsTheAudio()
        {
            AudioPresenter audio = MovePastASteadyTrack("battle");

            Assert.That(_runner.Rollback(), Is.True);

            Assert.That(audio.IsSteadyOn("theme"), Is.False, "a different track in the record is not kept");
            Assert.That(audio.SfxVoicesForTesting, Has.None.Matches<AudioSource>(source => source.isPlaying));
        }

        [Test]
        public void Reload_ClearsTheBuffer()
        {
            BeginAtTheFirstLine();
            RestAt(_runner.Playback.CurrentIndex + 3);
            Assert.That(_runner.CanRollback, Is.True, "the buffer has a record to go back to");

            StoryReloadResult result = _runner.Reload(Story.Replace("> two", "> two edited"));

            Assert.That(result.Status, Is.EqualTo(StoryReloadStatus.Reloaded));
            Assert.That(_runner.CanRollback, Is.False);
        }

        [Test]
        public void Stop_ClearsTheBuffer()
        {
            BeginAtTheFirstLine();
            RestAt(_runner.Playback.CurrentIndex + 3);
            Assert.That(_runner.CanRollback, Is.True, "the buffer has a record to go back to");

            _runner.Stop();
            _runner.Prepare();
            _runner.Begin();

            Assert.That(_runner.CanRollback, Is.False);
        }

        [Test]
        public void LanguageSwitch_KeepsTheBuffer()
        {
            _runner.languages = new[] { new LanguageEntry { code = "ru", name = "Русский", file = new TextAsset("{}") } };
            _runner.sourceLanguageCode = "en";
            _runner.sourceLanguageName = "English";
            _runner.SystemLanguageCode = () => "en";
            BeginAtTheFirstLine();
            RestAt(_runner.Playback.CurrentIndex + 3);
            Assert.That(_runner.CanRollback, Is.True, "the buffer has a record to go back to");

            _runner.Languages.Select("ru");

            Assert.That(_runner.CanRollback, Is.True, "the records still point into the same script");
        }
    }
}
