using System;
using System.IO;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ScriptChangedTests
    {
        private const string Source = "label start\n> One\ngosub sub\n> After\nlabel sub\n> S\n> T\nreturn\n";
        private string _directory;
        private JsonSaveStorage _storage;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeScriptChangedTests_" + Guid.NewGuid());
            _storage = new JsonSaveStorage(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        // Saves inside the subroutine, at "> T" (index 4), returning to "> After" (index 2).
        private NovelScript SaveInsideSub(string source = Source)
        {
            NovelScript script = new ScriptCompiler().Compile(source);
            var context = new StoryContext();
            context.Variables.Set("score", 7);
            var playback = new PlaybackController(script, context);
            playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = 4, CallStack = new[] { 2 } });
            Assert.That(new SaveLoadController(playback, context, "story", _storage).SaveTo("slot"), Is.True);
            return script;
        }

        private (SaveLoadController controller, StoryContext context, PlaybackController playback) Target(string source)
        {
            var context = new StoryContext();
            var playback = new PlaybackController(new ScriptCompiler().Compile(source), context);
            return (new SaveLoadController(playback, context, "story", _storage), context, playback);
        }

        private static void AssertUntouched(StoryContext context, PlaybackController playback)
        {
            Assert.That(context.Variables.Export(), Is.Empty);
            Assert.That(playback.CurrentIndex, Is.EqualTo(0));
            Assert.That(playback.CreateSnapshot().CallStack, Is.Empty);
        }

        [Test]
        public void SaveTo_WritesDateAndHashes()
        {
            NovelScript script = SaveInsideSub();

            SaveData data = _storage.Load("slot").Data;

            Assert.That(data.SavedAtUtc, Is.Not.Null);
            Assert.That(data.SavedAtUtc.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That((DateTime.UtcNow - data.SavedAtUtc.Value).TotalSeconds, Is.LessThan(5));
            Assert.That(data.PositionHash, Is.EqualTo(script.SegmentHash(new ScriptPosition { Label = "sub", Offset = 1 })));
            Assert.That(data.CallStackHashes, Is.EqualTo(new[] { script.SegmentHash(new ScriptPosition { Label = "start", Offset = 2 }) }));
        }

        [Test]
        public void EditedSegment_ScriptChanged_NothingTouched()
        {
            SaveInsideSub();
            var (controller, context, playback) = Target(Source.Replace("> S", "> Changed"));

            SaveLoadResult result = controller.LoadInto("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.ScriptChanged));
            Assert.That(result.Data, Is.Not.Null);
            AssertUntouched(context, playback);
        }

        [Test]
        public void EditedCallerSegment_ScriptChanged()
        {
            SaveInsideSub();
            var (controller, context, playback) = Target(Source.Replace("> One", "> Uno"));

            Assert.That(controller.LoadInto("slot").Status, Is.EqualTo(SaveLoadStatus.ScriptChanged));
            AssertUntouched(context, playback);
        }

        [Test]
        public void IgnoreScriptChanges_Loads()
        {
            SaveInsideSub();
            var (controller, context, playback) = Target(Source.Replace("> S", "> Changed"));

            SaveLoadResult result = controller.LoadInto("slot", ignoreScriptChanges: true);

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(playback.CurrentIndex, Is.EqualTo(4));
            Assert.That(context.Variables.GetInt("score"), Is.EqualTo(7));
        }

        [Test]
        public void EditElsewhere_Success()
        {
            SaveInsideSub();
            var (controller, _, playback) = Target("label intro\n> Hello\n" + Source + "label more\n> M\n");

            Assert.That(controller.LoadInto("slot").Status, Is.EqualTo(SaveLoadStatus.Success));
            // One command ("> Hello") now sits before the subroutine; the label-relative position follows it.
            Assert.That(playback.CurrentIndex, Is.EqualTo(5));
        }

        [Test]
        public void OldSave_LoadsWithoutCheck()
        {
            SaveInsideSub();
            SaveData old = _storage.Load("slot").Data;
            old.PositionHash = null;
            old.CallStackHashes = null;
            old.SavedAtUtc = null;
            _storage.Save("slot", old);
            var (controller, _, _) = Target(Source.Replace("> S", "> Changed"));

            Assert.That(controller.LoadInto("slot").Status, Is.EqualTo(SaveLoadStatus.Success));
        }

        [Test]
        public void Inspect_ChangesNothing()
        {
            SaveInsideSub();
            var changed = Target(Source.Replace("> S", "> Changed"));
            var same = Target(Source);
            var otherScript = new SaveLoadController(new PlaybackController(new ScriptCompiler().Compile(Source), new StoryContext()),
                new StoryContext(), "another", _storage);

            Assert.That(changed.controller.Inspect("slot").Status, Is.EqualTo(SaveLoadStatus.ScriptChanged));
            Assert.That(same.controller.Inspect("slot").Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(same.controller.Inspect("missing").Status, Is.EqualTo(SaveLoadStatus.NotFound));
            Assert.That(otherScript.Inspect("slot").Status, Is.EqualTo(SaveLoadStatus.ScriptMismatch));
            AssertUntouched(changed.context, changed.playback);
            AssertUntouched(same.context, same.playback);
        }
    }
}
