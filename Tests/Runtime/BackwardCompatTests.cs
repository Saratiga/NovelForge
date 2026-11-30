using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;

namespace NovelForge.Runtime.Tests
{
    // Task 15: the expression language is a superset of the 0.9.0 surface. A script that uses only the
    // old commands — 'label', '>' narration, 'Name:' dialogue, 'set', 'if'/'else'/'endif', 'choice',
    // 'jump', 'gosub'/'return', 'bg'/'music'/'sfx'/'wait' — must compile and run exactly as before:
    // labels resolve, set/if/choice behave, and every line keeps the '<label>_<ordinal>' id it had
    // (localization keys, read marks and saved segment hashes all depend on those ids).
    public class BackwardCompatTests
    {
        // Only the 0.9.0 surface: no expressions beyond a literal value, no 'elseif', no
        // interpolation, no loops, no functions, no 'include'.
        private static string Script(int startValue) =>
            "label start\n" +
            "  bg park_day\n" +
            "  music theme_calm\n" +
            "  sfx door\n" +
            "  wait 0.5\n" +
            "  > The park at noon.\n" +
            "  alice: Hello! #happy left\n" +
            "  set x = " + startValue + "\n" +
            "  if x == 5\n" +
            "    > Five.\n" +
            "  else\n" +
            "    > Not five.\n" +
            "  endif\n" +
            "  choice\n" +
            "    \"Go on\" -> second\n" +
            "    \"Stop\" -> stop\n" +
            "label second\n" +
            "  gosub helper\n" +
            "  > After the gosub.\n" +
            "  jump finish\n" +
            "label stop\n" +
            "  > Stopped.\n" +
            "  jump finish\n" +
            "label helper\n" +
            "  bob: In the helper. #neutral\n" +
            "  return\n" +
            "label finish\n" +
            "  end demo\n";

        private sealed class Played
        {
            public readonly RecordingDialoguePresenter Dialogue = new();
            public readonly RecordingChoicePresenter Choices = new();
            public readonly RecordingAudioPresenter Audio = new();
            public readonly RecordingBackgroundPresenter Backgrounds = new();
            public readonly RecordingTimingPresenter Timing = new();
            public readonly RecordingActorPresenter Actors = new();
            public readonly StoryContext Context;
            public readonly NovelScript Script;
            public readonly PlaybackController Controller;

            public Played(string source, int selection)
            {
                Choices.NextSelection = selection;
                Context = new StoryContext
                {
                    Dialogue = Dialogue,
                    Choices = Choices,
                    Audio = Audio,
                    Backgrounds = Backgrounds,
                    Timing = Timing,
                    Actors = Actors,
                };
                Script = new ScriptCompiler().Compile(source);
                Controller = new PlaybackController(Script, Context);
                CoroutineTestUtil.RunToCompletion(Controller.RunAll());
            }

            public string[] Lines => Dialogue.Calls.ConvertAll(call => call.text).ToArray();
        }

        [Test]
        public void OldStyleScript_CompilesAndRunsIdentically()
        {
            var played = new Played(Script(5), selection: 0);

            // Narration and dialogue, in the order the old surface showed them: the true branch, the
            // chosen option's label, the gosub target, then back after the gosub.
            Assert.That(played.Lines, Is.EqualTo(new[]
            {
                "The park at noon.",
                "Hello!",
                "Five.",
                "In the helper.",
                "After the gosub.",
            }));
            // '#emotion left' still selects the pose and the position.
            Assert.That(played.Context.Scene.Actors["alice"].Emotion, Is.EqualTo("happy"));
            Assert.That(played.Context.Scene.Actors["alice"].X, Is.EqualTo(ActorPlacement.LeftX));
            // The gosub returned to the line after the call, and the story ran to its 'end'.
            Assert.That(played.Controller.IsFinished, Is.True);
            Assert.That(played.Context.Variables.TryGet("x", out object x), Is.True);
            Assert.That(x, Is.EqualTo(5d));
        }

        [Test]
        public void OldStyleCommands_StillReachTheirPresenters()
        {
            var played = new Played(Script(5), selection: 0);

            Assert.That(played.Backgrounds.BackgroundCalls, Is.EqualTo(new[] { "park_day" }));
            Assert.That(played.Audio.MusicCalls, Is.EqualTo(new[] { "theme_calm" }));
            Assert.That(played.Audio.SfxCalls, Is.EqualTo(new[] { "door" }));
            Assert.That(played.Timing.Calls, Is.EqualTo(new[] { 0.5f }));
            Assert.That(played.Choices.Calls, Has.Count.EqualTo(1));
            CollectionAssert.AreEqual(new[] { "Go on", "Stop" }, played.Choices.Calls[0]);
        }

        [Test]
        public void OldStyleChoice_SecondOption_StillTakesItsLabel()
        {
            var played = new Played(Script(5), selection: 1);

            Assert.That(played.Lines, Is.EqualTo(new[] { "The park at noon.", "Hello!", "Five.", "Stopped." }));
            Assert.That(played.Controller.IsFinished, Is.True);
        }

        [Test]
        public void OldStyleIf_ElseBranch_StillRuns()
        {
            var played = new Played(Script(4), selection: 0);

            Assert.That(played.Lines, Is.EqualTo(new[]
            {
                "The park at noon.",
                "Hello!",
                "Not five.",
                "In the helper.",
                "After the gosub.",
            }));
        }

        // The ids the old compiler gave these lines, unchanged: saves, translations and read marks made
        // with 0.9.0 keep pointing at the same lines.
        [Test]
        public void OldStyleLines_KeepTheirLocalizationIds()
        {
            var ids = new List<LineIdEntry>();

            new ScriptCompiler().Compile(Script(5), ids);

            Assert.That(ids, Is.EqualTo(new[]
            {
                new LineIdEntry(6, "start_1", false, "The park at noon."),
                new LineIdEntry(7, "start_2", false, "Hello!"),
                new LineIdEntry(10, "start_3", false, "Five."),
                new LineIdEntry(12, "start_4", false, "Not five."),
                new LineIdEntry(15, "start_5", false, "Go on"),
                new LineIdEntry(16, "start_6", false, "Stop"),
                new LineIdEntry(19, "second_1", false, "After the gosub."),
                new LineIdEntry(22, "stop_1", false, "Stopped."),
                new LineIdEntry(25, "helper_1", false, "In the helper."),
            }));
        }
    }
}
