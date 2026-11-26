using System.IO;
using System.Linq;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class SaveLoadHistoryTests
    {
        private const string Source = "label start\nend done\n";

        private string _directory;
        private JsonSaveStorage _storage;
        private NovelScript _script;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeSaveLoadHistoryTests_" + System.Guid.NewGuid());
            _storage = new JsonSaveStorage(_directory);
            _script = new ScriptCompiler().Compile(Source);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        private (StoryContext context, SaveLoadController controller) Session(string scriptId = "test-script", ReadLog log = null)
        {
            var context = new StoryContext { Reading = new ReadingState("story", log) };
            var controller = new SaveLoadController(new PlaybackController(_script, context), context, scriptId, _storage);
            return (context, controller);
        }

        private static HistoryEntry Line(string who, string text) =>
            new HistoryEntry { Kind = HistoryEntryKind.Line, CharacterId = who, Text = text };

        [Test]
        public void History_RoundTrip_KeepsLineId()
        {
            var (context, controller) = Session();
            context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, LineId = "hi", Text = "Hi" });

            controller.SaveTo("slot1");

            Assert.That(_storage.Load("slot1").Data.History[0].LineId, Is.EqualTo("hi"));
        }

        [Test]
        public void History_OldSaveWithoutLineId_Loads()
        {
            var (context, controller) = Session();
            context.Reading.AddHistory(Line("alice", "Hi"));
            controller.SaveTo("slot1");
            string path = Directory.GetFiles(_directory)[0];
            string json = File.ReadAllText(path);
            Assert.That(json, Does.Contain("LineId"));
            File.WriteAllText(path, json.Replace("\"LineId\":null,", "").Replace("\"LineId\": null,", ""));

            Assert.That(_storage.Load("slot1").Data.History[0].LineId, Is.Null);
            Assert.That(_storage.Load("slot1").Data.History[0].Text, Is.EqualTo("Hi"));
        }

        [Test]
        public void Commands_WriteTheLineIdIntoHistory()
        {
            NovelScript script = new ScriptCompiler().Compile("> One @one\nchoice\n\"Yes\" @yes -> a\nlabel a\nend e\n");
            var context = new StoryContext
            {
                Dialogue = new RecordingDialoguePresenter(),
                Choices = new RecordingChoicePresenter(),
                Reading = new ReadingState("story", new ReadLog(new MemoryReadLogStorage())),
            };
            var pointer = new StoryPointer();
            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, pointer));
            CoroutineTestUtil.RunToCompletion(script.Commands[1].Execute(context, pointer));

            Assert.That(context.Reading.History.Select(e => e.LineId), Is.EqualTo(new[] { "one", "yes" }));
        }

        [Test]
        public void Save_WritesHistory()
        {
            var (context, controller) = Session();
            context.Reading.AddHistory(Line("alice", "Hi"));
            context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Choice, Text = "Yes" });

            controller.SaveTo("slot1");

            SaveData saved = _storage.Load("slot1").Data;
            Assert.That(saved.History.Select(e => e.Text), Is.EqualTo(new[] { "Hi", "Yes" }));
        }

        [Test]
        public void JsonRoundTrip_KeepsHistory()
        {
            var (context, controller) = Session();
            context.Reading.AddHistory(Line("alice", "Hi"));
            context.Reading.AddHistory(Line(null, "Rain."));
            context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Choice, Text = "Yes" });
            controller.SaveTo("slot1");

            var (loaded, loader) = Session();
            Assert.That(loader.LoadInto("slot1").Status, Is.EqualTo(SaveLoadStatus.Success));

            var history = loaded.Reading.History;
            Assert.That(history.Select(e => e.Kind), Is.EqualTo(new[] { HistoryEntryKind.Line, HistoryEntryKind.Line, HistoryEntryKind.Choice }));
            Assert.That(history.Select(e => e.CharacterId), Is.EqualTo(new[] { "alice", null, null }));
            Assert.That(history.Select(e => e.Text), Is.EqualTo(new[] { "Hi", "Rain.", "Yes" }));
        }

        [Test]
        public void OldSave_LoadsWithEmptyHistory()
        {
            _storage.Save("slot1", new SaveData { ScriptId = "test-script", Position = _script.ToPosition(0), History = null });
            var (context, controller) = Session();
            context.Reading.AddHistory(Line("alice", "stale"));

            Assert.That(controller.LoadInto("slot1").Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(context.Reading.History, Is.Empty);
        }

        [Test]
        public void FailedLoad_KeepsCurrentHistory()
        {
            var (saver, saveController) = Session("other-script");
            saver.Reading.AddHistory(Line("bob", "saved"));
            saveController.SaveTo("slot1");
            var (context, controller) = Session();
            context.Reading.AddHistory(Line("alice", "current"));

            Assert.That(controller.LoadInto("slot1").Status, Is.EqualTo(SaveLoadStatus.ScriptMismatch));
            Assert.That(context.Reading.History.Select(e => e.Text), Is.EqualTo(new[] { "current" }));
        }

        [Test]
        public void Save_FlushesReadLog()
        {
            var logStorage = new MemoryReadLogStorage();
            var (context, controller) = Session(log: new ReadLog(logStorage));
            context.Reading.MarkLineRead("start_1");

            controller.SaveTo("slot1");

            Assert.That(logStorage.Saves.Count, Is.EqualTo(1));
        }

        [Test]
        public void NoReadingState_SavesAndLoadsAsBefore()
        {
            var context = new StoryContext();
            var controller = new SaveLoadController(new PlaybackController(_script, context), context, "test-script", _storage);

            controller.SaveTo("slot1");

            Assert.That(_storage.Load("slot1").Data.History, Is.Null);
            Assert.That(controller.LoadInto("slot1").Status, Is.EqualTo(SaveLoadStatus.Success));
        }
    }
}
