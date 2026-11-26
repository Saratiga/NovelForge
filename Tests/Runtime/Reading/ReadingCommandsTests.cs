using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ReadingCommandsTests
    {
        private MemoryReadLogStorage _storage;
        private ReadingState _reading;

        [SetUp]
        public void SetUp()
        {
            _storage = new MemoryReadLogStorage();
            _reading = new ReadingState("story", new ReadLog(_storage));
        }

        private static void Run(Command command, StoryContext context) =>
            CoroutineTestUtil.RunToCompletion(command.Execute(context, new StoryPointer()));

        private static ChoiceCommand YesNo()
        {
            var command = new ChoiceCommand(TestTemplates.Literals("Yes", "No"), new[] { "c_1", "c_2" }, null, optionCount: 2);
            command.ResolveTarget(0, 10);
            command.ResolveTarget(1, 20);
            return command;
        }

        [Test]
        public void Line_RecordedAfterPresenterReturns()
        {
            var dialogue = new RecordingDialoguePresenter();
            int historyDuringLine = -1;
            bool readDuringLine = true;
            dialogue.OnShowLine = () =>
            {
                historyDuringLine = _reading.History.Count;
                readDuringLine = _reading.IsLineRead("start_1");
            };
            var context = new StoryContext { Dialogue = dialogue, Reading = _reading };

            Run(new SayLineCommand("alice", TestTemplates.Literal("Hi"), null, null, "start_1"), context);

            Assert.That(historyDuringLine, Is.EqualTo(0));
            Assert.That(readDuringLine, Is.False);
            Assert.That(_reading.History.Count, Is.EqualTo(1));
            Assert.That(_reading.History[0].Kind, Is.EqualTo(HistoryEntryKind.Line));
            Assert.That(_reading.History[0].CharacterId, Is.EqualTo("alice"));
            Assert.That(_reading.History[0].Text, Is.EqualTo("Hi"));
            Assert.That(_reading.IsLineRead("start_1"), Is.True);
        }

        [Test]
        public void Line_PassesAlreadyRead()
        {
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue, Reading = _reading };

            Run(new SayLineCommand("alice", TestTemplates.Literal("Hi"), null, null, "hi"), context);
            Run(new SayLineCommand("alice", TestTemplates.Literal("Hi"), null, null, "hi"), context);

            Assert.That(dialogue.Calls[0].alreadyRead, Is.False);
            Assert.That(dialogue.Calls[1].alreadyRead, Is.True);
        }

        [Test]
        public void Narration_RecordedWithNullCharacter()
        {
            var context = new StoryContext { Dialogue = new RecordingDialoguePresenter(), Reading = _reading };

            Run(new SayLineCommand(null, TestTemplates.Literal("Rain."), null, null, "start_1"), context);

            Assert.That(_reading.History[0].CharacterId, Is.Null);
            Assert.That(_reading.History[0].Text, Is.EqualTo("Rain."));
        }

        [Test]
        public void Line_UsesLocalizedText()
        {
            var context = new StoryContext
            {
                Dialogue = new RecordingDialoguePresenter(),
                Reading = _reading,
                Localization = LocalizationTable.FromJson("{\"start_1\": \"Привет\"}"),
            };

            Run(new SayLineCommand("alice", TestTemplates.Literal("Hi"), null, null, "start_1"), context);

            Assert.That(_reading.History[0].Text, Is.EqualTo("Привет"));
        }

        [Test]
        public void Choice_RecordsPickedTextAndStopsSkip()
        {
            var context = new StoryContext { Choices = new RecordingChoicePresenter { NextSelection = 1 }, Reading = _reading };
            _reading.MarkLineRead("start_1");
            _reading.Mode = ReadingMode.Skip;

            Run(YesNo(), context);

            Assert.That(_reading.History[0].Kind, Is.EqualTo(HistoryEntryKind.Choice));
            Assert.That(_reading.History[0].Text, Is.EqualTo("No"));
            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Normal));
            Assert.That(_storage.Saves.Count, Is.EqualTo(1));
        }

        [Test]
        public void Choice_StopsSkipBeforeItIsShown()
        {
            var choices = new RecordingChoicePresenter();
            ReadingMode modeOnScreen = ReadingMode.Skip;
            choices.OnPresent = () => modeOnScreen = _reading.Mode;
            var context = new StoryContext { Choices = choices, Reading = _reading };
            _reading.Mode = ReadingMode.Skip;

            Run(YesNo(), context);

            Assert.That(modeOnScreen, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void Choice_RecordsLocalizedText()
        {
            var context = new StoryContext
            {
                Choices = new RecordingChoicePresenter { NextSelection = 1 },
                Reading = _reading,
                Localization = LocalizationTable.FromJson("{\"c_2\": \"Нет\"}"),
            };

            Run(YesNo(), context);

            Assert.That(_reading.History[0].Text, Is.EqualTo("Нет"));
        }

        [Test]
        public void Choice_KeepsAutoMode()
        {
            var context = new StoryContext { Choices = new RecordingChoicePresenter(), Reading = _reading };
            _reading.Mode = ReadingMode.Auto;

            Run(YesNo(), context);

            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Auto));
        }

        [Test]
        public void Wait_ReturnsAtOnceWhileSkipping()
        {
            var timing = new RecordingTimingPresenter();
            var context = new StoryContext { Timing = timing, Reading = _reading };

            _reading.Mode = ReadingMode.Skip;
            Run(new WaitCommand(5f), context);
            Assert.That(timing.Calls, Is.Empty);

            _reading.Mode = ReadingMode.Normal;
            Run(new WaitCommand(5f), context);
            Assert.That(timing.Calls, Is.EqualTo(new[] { 5f }));
        }

        [Test]
        public void Sfx_SilentWhileSkipping()
        {
            var audio = new RecordingAudioPresenter();
            var context = new StoryContext { Audio = audio, Reading = _reading };

            _reading.Mode = ReadingMode.Skip;
            Run(new PlaySfxCommand("door"), context);
            Assert.That(audio.SfxCalls, Is.Empty);

            _reading.Mode = ReadingMode.Normal;
            Run(new PlaySfxCommand("door"), context);
            Assert.That(audio.SfxCalls, Is.EqualTo(new[] { "door" }));
        }

        [Test]
        public void NullReading_BehavesAsBefore()
        {
            var dialogue = new RecordingDialoguePresenter();
            var timing = new RecordingTimingPresenter();
            var audio = new RecordingAudioPresenter();
            var context = new StoryContext { Dialogue = dialogue, Timing = timing, Audio = audio, Choices = new RecordingChoicePresenter() };

            Run(new SayLineCommand("alice", TestTemplates.Literal("Hi"), null, null, "start_1"), context);
            Run(new WaitCommand(1f), context);
            Run(new PlaySfxCommand("door"), context);
            Run(YesNo(), context);

            Assert.That(dialogue.Calls[0].alreadyRead, Is.False);
            Assert.That(timing.Calls.Count, Is.EqualTo(1));
            Assert.That(audio.SfxCalls.Count, Is.EqualTo(1));
        }
    }
}
