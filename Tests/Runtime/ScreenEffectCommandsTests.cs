using System.Collections;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class ScreenEffectCommandsTests
    {
        private static StoryContext Run(string line, RecordingEffectsPresenter effects = null)
        {
            var context = new StoryContext { Effects = effects };
            var playback = new PlaybackController(new ScriptCompiler().Compile(line + "\n"), context);
            CoroutineTestUtil.RunToCompletion(playback.RunAll());
            return context;
        }

        [TestCase("fade out", "out #000000 0.5")]
        [TestCase("fade out white", "out #FFFFFF 0.5")]
        [TestCase("fade out #102030 1.5", "out #102030 1.5")]
        [TestCase("fade out 2", "out #000000 2")]
        [TestCase("fade out black 0", "out #000000 0")]
        [TestCase("fade in", "in 0.5")]
        [TestCase("fade in 1", "in 1")]
        [TestCase("flash", "flash #FFFFFF 0.5")]
        [TestCase("flash #FF0000 0.2", "flash #FF0000 0.2")]
        [TestCase("flash black", "flash #000000 0.5")]
        [TestCase("shake", "shake 0.02 0.5")]
        [TestCase("shake 0.05", "shake 0.05 0.5")]
        [TestCase("shake 0.05 1", "shake 0.05 1")]
        public void Arguments_ReachThePresenter(string line, string expected)
        {
            var effects = new RecordingEffectsPresenter();

            Run(line, effects);

            Assert.That(effects.Calls, Is.EqualTo(new[] { expected }));
        }

        [TestCase("fade")]
        [TestCase("fade up")]
        [TestCase("fade in white")]
        [TestCase("fade out red")]
        [TestCase("fade out #12345")]
        [TestCase("fade out black 1 2")]
        [TestCase("fade out -1")]
        [TestCase("fade out 1,5")]
        [TestCase("fade out NaN")]
        [TestCase("flash 1 2")]
        [TestCase("shake 0")]
        [TestCase("shake -0.1")]
        [TestCase("shake 0.3")]
        [TestCase("shake 0.05 -1")]
        [TestCase("shake 0.05 1 2")]
        [TestCase("shake strong")]
        public void BadArguments_AreACompileErrorAtTheLine(string line)
        {
            var e = Assert.Throws<ParseException>(() => new ScriptCompiler().Compile("> first\n" + line + "\n"));

            Assert.That(e.LineNumber, Is.EqualTo(2));
            Assert.That(e.Message, Does.Contain("rejected arguments"));
        }

        [TestCase("fade out 1,5")]
        [TestCase("fade in 1,5")]
        [TestCase("flash 1,5")]
        [TestCase("flash white 1,5")]
        [TestCase("shake 0.05 1,5")]
        public void SecondsWithAComma_AreCalledNotANumber(string line)
        {
            var e = Assert.Throws<ParseException>(() => new ScriptCompiler().Compile(line + "\n"));

            Assert.That(e.Message, Does.Contain("'1,5' is not a number"));
            Assert.That(e.Message, Does.Not.Contain("colour"));
        }

        [Test]
        public void AWordThatIsNoColour_IsStillCalledNotAColour()
        {
            var e = Assert.Throws<ParseException>(() => new ScriptCompiler().Compile("fade out red\n"));

            Assert.That(e.Message, Does.Contain("'red' is not a colour"));
        }

        [TestCase("fade in 1e30")]
        [TestCase("fade out 601")]
        [TestCase("flash 1e30")]
        [TestCase("shake 0.05 1e30")]
        public void SecondsBeyondTheLimit_AreACompileError(string line)
        {
            var e = Assert.Throws<ParseException>(() => new ScriptCompiler().Compile(line + "\n"));

            Assert.That(e.Message, Does.Contain("seconds"));
        }

        [Test]
        public void SecondsAtTheLimit_AreAccepted()
        {
            Assert.DoesNotThrow(() => new ScriptCompiler().Compile("fade out 600\n"));
        }

        [Test]
        public void StrengthAtTheLimit_IsAccepted()
        {
            var effects = new RecordingEffectsPresenter();

            Run("shake 0.2", effects);

            Assert.That(effects.Calls, Is.EqualTo(new[] { "shake 0.2 0.5" }));
        }

        [Test]
        public void FadeOut_SetsTheSceneEvenWithNoPresenter()
        {
            StoryContext context = Run("fade out #102030");

            Assert.That(context.Scene.Fade, Is.EqualTo("#102030"));
        }

        [Test]
        public void FadeIn_ClearsTheScene()
        {
            var context = new StoryContext();
            var playback = new PlaybackController(new ScriptCompiler().Compile("fade out\nfade in\n"), context);

            CoroutineTestUtil.RunToCompletion(playback.RunAll());

            Assert.That(context.Scene.Fade, Is.Null);
        }

        [TestCase("flash")]
        [TestCase("shake")]
        public void FlashAndShake_LeaveTheScene(string line)
        {
            Assert.That(Run(line).Scene.Fade, Is.Null);
        }

        [TestCase("fade out")]
        [TestCase("fade in")]
        [TestCase("flash")]
        [TestCase("shake")]
        public void NoPresenter_LogsNothingAndEnds(string line)
        {
            Run(line);

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Replay_SetsTheFadeOnce()
        {
            var effects = new RecordingEffectsPresenter();
            var context = new StoryContext { Effects = effects };
            context.Scene.Fade = "#102030";

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            Assert.That(effects.Calls, Is.EqualTo(new[] { "set #102030" }));
        }

        private class ChecksTheFadeFirst : IBackgroundPresenter
        {
            public RecordingEffectsPresenter Effects;
            public int FadesSetBeforeTheBackground = -1;

            public IEnumerator ShowBackground(string backgroundId)
            {
                FadesSetBeforeTheBackground = Effects.Calls.Count;
                yield break;
            }

            public IEnumerator ShowCg(string cgId)
            {
                yield break;
            }

            public IEnumerator HideCg()
            {
                yield break;
            }
        }

        // A load fades the background in over time: a faded scene must be covered before that starts.
        [Test]
        public void Replay_SetsTheFadeBeforeTheBackground()
        {
            var effects = new RecordingEffectsPresenter();
            var backgrounds = new ChecksTheFadeFirst { Effects = effects };
            var context = new StoryContext { Effects = effects, Backgrounds = backgrounds };
            context.Scene.Fade = "#000000";
            context.Scene.Background = "room";

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            Assert.That(backgrounds.FadesSetBeforeTheBackground, Is.EqualTo(1));
        }

        [Test]
        public void Replay_WithoutAFade_CallsNothing()
        {
            var effects = new RecordingEffectsPresenter();
            var context = new StoryContext { Effects = effects };

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            Assert.That(effects.Calls, Is.Empty);
        }

        [Test]
        public void Replay_ABadStoredColour_WarnsAndGoesOn()
        {
            var effects = new RecordingEffectsPresenter();
            var context = new StoryContext { Effects = effects };
            context.Scene.Fade = "not a colour";
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("NovelForge: .*not a colour"));

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            Assert.That(effects.Calls, Is.Empty);
        }

        [Test]
        public void CopyFrom_CopiesTheFade()
        {
            var copy = new SceneState();

            copy.CopyFrom(new SceneState { Fade = "#102030" });

            Assert.That(copy.Fade, Is.EqualTo("#102030"));
        }

        [Test]
        public void Fade_SurvivesAJsonRoundTrip()
        {
            string json = JsonConvert.SerializeObject(new SceneState { Fade = "#102030" });

            Assert.That(JsonConvert.DeserializeObject<SceneState>(json).Fade, Is.EqualTo("#102030"));
        }

        [Test]
        public void SceneJsonWithoutAFade_LoadsAsNull()
        {
            Assert.That(JsonConvert.DeserializeObject<SceneState>("{\"Background\":\"room\"}").Fade, Is.Null);
        }

        [TestCase("fade")]
        [TestCase("flash")]
        [TestCase("shake")]
        public void CustomCommand_WithAnEffectName_IsRejected(string name)
        {
            var registry = CommandRegistry.CreateDefault();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex($"'{name}'.*built-in command"));

            CommandRegistry.RegisterTypes(registry, new[] { (name, typeof(TestPingCommand)) });

            registry.TryCreate(name, name == "fade" ? "out" : "", out Command command);
            Assert.That(command, Is.Not.InstanceOf<TestPingCommand>());
        }

        [Test]
        public void EffectNames_AreInTheDefaultRegistry()
        {
            var names = CommandRegistry.CreateDefault().RegisteredNames;

            Assert.That(names, Does.Contain("fade").And.Contain("flash").And.Contain("shake"));
        }

        [Test]
        public void EffectLine_IsNotReadAsDialogue()
        {
            var script = new ScriptCompiler().Compile("fade out\n");

            Assert.That(script.Commands[0], Is.InstanceOf<FadeCommand>());
        }
    }
}
