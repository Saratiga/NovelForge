using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class EndCommandTests
    {
        private string _directory;

        [SetUp]
        public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), "NovelForgeEndTests_" + Guid.NewGuid());

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        private static (StoryContext context, PlaybackController playback, RecordingDialoguePresenter dialogue) Play(string source)
        {
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue };
            var playback = new PlaybackController(new ScriptCompiler().Compile(source), context);
            CoroutineTestUtil.RunToCompletion(playback.RunAll());
            return (context, playback, dialogue);
        }

        [Test]
        public void End_SetsEndingAndFinishes()
        {
            var (context, playback, dialogue) = Play("label start\n> A\nend good\n> never\n");

            Assert.That(context.Ending, Is.EqualTo("good"));
            Assert.That(playback.IsFinished, Is.True);
            Assert.That(dialogue.Calls.Select(c => c.text), Is.EqualTo(new[] { "A" }));
        }

        [Test]
        public void End_WithoutName_FinishesWithNoEndingName()
        {
            var (context, playback, dialogue) = Play("label start\n> A\nend\n");

            Assert.That(context.Ending, Is.Null);
            Assert.That(playback.IsFinished, Is.True);
            Assert.That(dialogue.Calls.Select(c => c.text), Is.EqualTo(new[] { "A" }));
        }

        [Test]
        public void End_WithTwoWords_IsCompileError()
        {
            var e = Assert.Throws<ParseException>(() => new ScriptCompiler().Compile("label start\nend good bad\n"));
            StringAssert.Contains("2", e.Message);
        }

        [Test]
        public void End_InsideGosub_FinishesStory()
        {
            var (context, playback, dialogue) = Play("label start\ngosub sub\n> after\nlabel sub\nend bad\n");

            Assert.That(context.Ending, Is.EqualTo("bad"));
            Assert.That(playback.IsFinished, Is.True);
            Assert.That(dialogue.Calls, Is.Empty);
        }

        [Test]
        public void Ending_SurvivesSaveAndLoad()
        {
            const string source = "label start\n> A\nend good\n";
            var storage = new JsonSaveStorage(_directory);
            var (context, playback, _) = Play(source);
            new SaveLoadController(playback, context, "s", storage).SaveTo("slot");

            var loaded = new StoryContext();
            var loadedPlayback = new PlaybackController(new ScriptCompiler().Compile(source), loaded);
            SaveLoadResult result = new SaveLoadController(loadedPlayback, loaded, "s", storage).LoadInto("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(loadedPlayback.IsFinished, Is.True);
            Assert.That(loaded.Ending, Is.EqualTo("good"));
        }

        [Test]
        public void SaveWithoutEnding_LoadsWithNoEnding()
        {
            const string source = "label start\n> A\n";
            var storage = new JsonSaveStorage(_directory);
            var context = new StoryContext { Ending = "stale" };
            var playback = new PlaybackController(new ScriptCompiler().Compile(source), new StoryContext());
            new SaveLoadController(playback, new StoryContext(), "s", storage).SaveTo("slot");

            SaveLoadResult result = new SaveLoadController(new PlaybackController(new ScriptCompiler().Compile(source), context), context, "s", storage)
                .LoadInto("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(context.Ending, Is.Null);
        }

        [Test]
        public void EndIsAKeyword() => Assert.That(DslGrammar.Keywords, Does.Contain("end"));
    }
}
