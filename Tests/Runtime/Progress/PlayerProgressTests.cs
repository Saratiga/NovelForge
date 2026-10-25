using System.Collections.Generic;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class PlayerProgressTests
    {
        private static void Run(string source, StoryContext context)
        {
            var playback = new PlaybackController(new ScriptCompiler().Compile(source), context);
            CoroutineTestUtil.RunToCompletion(playback.RunAll());
        }

        [Test]
        public void MarkEnding_SavesOnce()
        {
            var storage = new MemoryProgressStorage();
            var progress = new PlayerProgress(storage);
            int changes = 0;
            progress.Changed += () => changes++;

            progress.MarkEnding("good");
            progress.MarkEnding("good");

            Assert.That(progress.HasEnding("good"), Is.True);
            Assert.That(progress.HasEnding("bad"), Is.False);
            Assert.That(storage.Saves, Has.Count.EqualTo(1));
            Assert.That(storage.Saves[0].Endings, Is.EqualTo(new[] { "good" }));
            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void MarkCg_SavesBothLists()
        {
            var storage = new MemoryProgressStorage { Initial = new ProgressData { Endings = new List<string> { "good" } } };
            var progress = new PlayerProgress(storage);

            progress.MarkCg("photo");

            Assert.That(progress.HasSeenCg("photo"), Is.True);
            Assert.That(storage.Saves[0].Endings, Is.EqualTo(new[] { "good" }));
            Assert.That(storage.Saves[0].Cgs, Is.EqualTo(new[] { "photo" }));
        }

        [Test]
        public void EmptyNames_Ignored()
        {
            var storage = new MemoryProgressStorage();
            var progress = new PlayerProgress(storage);

            progress.MarkEnding(null);
            progress.MarkEnding("");
            progress.MarkCg(null);

            Assert.That(progress.Endings, Is.Empty);
            Assert.That(progress.SeenCgs, Is.Empty);
            Assert.That(storage.Saves, Is.Empty);
        }

        [Test]
        public void NullLists_LoadEmpty()
        {
            var storage = new MemoryProgressStorage { Initial = new ProgressData { Endings = null, Cgs = null } };

            var progress = new PlayerProgress(storage);

            Assert.That(progress.Endings, Is.Empty);
            Assert.That(progress.SeenCgs, Is.Empty);
        }

        [Test]
        public void EndCommand_MarksEnding()
        {
            var progress = new PlayerProgress(new MemoryProgressStorage());

            Run("label start\nend good\n", new StoryContext { Progress = progress });

            Assert.That(progress.HasEnding("good"), Is.True);
        }

        [Test]
        public void CgCommand_MarksCg_HideDoesNot()
        {
            var progress = new PlayerProgress(new MemoryProgressStorage());
            var context = new StoryContext { Progress = progress, Backgrounds = new RecordingBackgroundPresenter() };

            Run("label start\ncg photo\ncg hide\n", context);

            Assert.That(progress.SeenCgs, Is.EquivalentTo(new[] { "photo" }));
        }

        [Test]
        public void CgWhileSkipping_Marked()
        {
            var progress = new PlayerProgress(new MemoryProgressStorage());
            var reading = new ReadingState("story", new ReadLog(new MemoryReadLogStorage())) { Mode = ReadingMode.Skip };
            var context = new StoryContext { Progress = progress, Reading = reading, Backgrounds = new RecordingBackgroundPresenter() };

            Run("label start\ncg photo\n", context);

            Assert.That(progress.HasSeenCg("photo"), Is.True);
        }

        [Test]
        public void ReplayAfterLoad_MarksNothing()
        {
            var progress = new PlayerProgress(new MemoryProgressStorage());
            var context = new StoryContext { Progress = progress, Backgrounds = new RecordingBackgroundPresenter() };
            context.Scene.Cg = "photo";

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            Assert.That(progress.SeenCgs, Is.Empty);
        }

        [Test]
        public void NoProgress_NoCrash()
        {
            var context = new StoryContext { Backgrounds = new RecordingBackgroundPresenter() };

            Assert.DoesNotThrow(() => Run("label start\ncg photo\nend good\n", context));
            Assert.That(context.Ending, Is.EqualTo("good"));
        }
    }
}
