using System.Collections;
using NUnit.Framework;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null)
                Object.DestroyImmediate(_go);
        }

        private NovelRunner CreateRunner()
        {
            _go = new GameObject("NovelRunner");
            var runner = _go.AddComponent<NovelRunner>();
            runner.dialogue = _go.AddComponent<DialoguePresenter>();
            runner.choices = _go.AddComponent<ChoiceView>();
            runner.audio = _go.AddComponent<AudioPresenter>();
            runner.backgrounds = _go.AddComponent<BackgroundPresenter>();
            return runner;
        }

        private static NovelScriptAsset CreateScriptAsset(string source)
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.Source = source;
            return asset;
        }

        // Unity's real coroutine engine auto-drives a yielded IEnumerator to completion
        // before resuming its parent; a plain "while (routine.MoveNext())" does not, so
        // nested yields (e.g. RunAndNotify's "yield return Playback.RunAll()") must be
        // flattened by hand here to match production behavior.
        private static void Pump(IEnumerator routine)
        {
            while (routine.MoveNext())
            {
                if (routine.Current is IEnumerator nested)
                    Pump(nested);
            }
        }

        [Test]
        public void Prepare_WiresAssignedPresentersIntoContext()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("label start\nreturn\n");

            runner.Prepare();

            Assert.AreSame(runner.dialogue, runner.Context.Dialogue);
            Assert.AreSame(runner.choices, runner.Context.Choices);
            Assert.AreSame(runner.audio, runner.Context.Audio);
            Assert.AreSame(runner.backgrounds, runner.Context.Backgrounds);
            Assert.IsInstanceOf<UnityTimingPresenter>(runner.Context.Timing);
        }

        [Test]
        public void Prepare_UsesAssignedTimingPresenter()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("label start\nreturn\n");
            var timing = new NovelForge.Runtime.Tests.RecordingTimingPresenter();
            runner.Timing = timing;

            runner.Prepare();

            Assert.AreSame(timing, runner.Context.Timing);
        }

        [Test]
        public void RunAndNotify_ScriptRunsToCompletion_RaisesOnFinishedExactlyOnce()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("label start\nreturn\n");
            runner.Prepare();
            int finishedCount = 0;
            runner.OnFinished += () => finishedCount++;

            // A top-level script ends via "return" with an empty call stack — ReturnCommand
            // logs this at Error severity by design (see Runtime/Commands/Builtin/ReturnCommand.cs).
            LogAssert.Expect(LogType.Error, "NovelForge: 'return' with an empty call stack — ending playback.");
            Pump(runner.RunAndNotify());

            Assert.IsTrue(runner.Playback.IsFinished);
            Assert.AreEqual(1, finishedCount);
        }

        [Test]
        public void RunAndNotify_ReplaysSceneBeforeFirstCommand()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("label a\nAlice: hi\n");
            runner.Prepare();
            var recorder = new NovelForge.Runtime.Tests.OrderRecordingPresenter();
            runner.Context.Backgrounds = recorder;
            runner.Context.Dialogue = recorder;
            runner.Context.Scene.Background = "room";

            Pump(runner.RunAndNotify());

            CollectionAssert.AreEqual(new[] { "bg:room", "line:Alice:hi" }, recorder.Log);
        }

        private class SlowMusicPresenter : IAudioPresenter
        {
            private readonly System.Collections.Generic.List<string> _log;

            public SlowMusicPresenter(System.Collections.Generic.List<string> log) => _log = log;

            public IEnumerator PlayMusic(string trackId)
            {
                for (int i = 0; i < 100; i++)
                    yield return null;
                _log.Add($"music-done:{trackId}");
            }

            public IEnumerator StopMusic()
            {
                yield break;
            }

            public IEnumerator PlaySfx(string clipId)
            {
                yield break;
            }
        }

        [Test]
        public void RunAndNotify_ReplayedMusicDoesNotDelayFirstLine()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("label a\nAlice: hi\n");
            runner.Prepare();
            var recorder = new NovelForge.Runtime.Tests.OrderRecordingPresenter();
            runner.Context.Dialogue = recorder;
            runner.Context.Audio = new SlowMusicPresenter(recorder.Log);
            runner.Context.Scene.Music = "theme";

            Pump(runner.RunAndNotify());

            Assert.AreEqual("line:Alice:hi", recorder.Log[0]);
        }

        [Test]
        public void Play_MissingScript_LogsError_DoesNotThrow_PlaybackStaysNull()
        {
            NovelRunner runner = CreateRunner();

            LogAssert.Expect(LogType.Error, "NovelForge: NovelRunner has no script assigned — call Prepare with a NovelScriptAsset.");
            Assert.DoesNotThrow(() => runner.Play());
            Assert.IsNull(runner.Playback);
        }

        [Test]
        public void Prepare_InvalidScript_LogsError_DoesNotThrow_PlaybackStaysNull()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("jump nowhere\n");

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("NovelForge: could not compile script"));
            Assert.DoesNotThrow(() => runner.Prepare());
            Assert.IsNull(runner.Playback);
        }

        [Test]
        public void Prepare_HidesChoiceButtonsLeftByThePreviousRun()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("label start\nreturn\n");
            var button = new GameObject("Option").AddComponent<UnityEngine.UI.Button>();
            try
            {
                runner.choices.optionButtons = new[] { button };
                button.gameObject.SetActive(true);

                runner.Prepare();

                Assert.IsFalse(button.gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(button.gameObject);
            }
        }

        [Test]
        public void Prepare_ClearsWhatThePreviousRunLeftOnScreen()
        {
            NovelRunner runner = CreateRunner();
            runner.script = CreateScriptAsset("label start\nreturn\n");
            var cgSlot = new GameObject("CgSlot").AddComponent<SpriteRenderer>();
            try
            {
                cgSlot.sprite = Sprite.Create(new Texture2D(4, 4), new Rect(0, 0, 4, 4), Vector2.zero);
                runner.backgrounds.cgSlot = cgSlot;

                runner.Prepare();

                Assert.IsNull(cgSlot.sprite);
                Assert.AreEqual(0f, cgSlot.color.a, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(cgSlot.gameObject);
            }
        }
    }
}
