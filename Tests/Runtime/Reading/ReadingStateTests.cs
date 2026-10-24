using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ReadingStateTests
    {
        private static HistoryEntry Line(string text) => new HistoryEntry { Kind = HistoryEntryKind.Line, Text = text };

        [Test]
        public void ModeChanged_FiresOncePerChange()
        {
            var state = new ReadingState("story", null);
            var seen = new List<ReadingMode>();
            state.ModeChanged += seen.Add;

            state.Mode = ReadingMode.Auto;
            state.Mode = ReadingMode.Auto;
            state.Mode = ReadingMode.Skip;

            Assert.That(seen, Is.EqualTo(new[] { ReadingMode.Auto, ReadingMode.Skip }));
        }

        [Test]
        public void AddHistory_DropsOldestPastLimit()
        {
            var state = new ReadingState("story", null) { HistoryLimit = 3 };
            foreach (string text in new[] { "1", "2", "3", "4", "5" })
                state.AddHistory(Line(text));

            Assert.That(state.History.Select(e => e.Text), Is.EqualTo(new[] { "3", "4", "5" }));
        }

        [Test]
        public void RestoreHistory_AppliesLimit()
        {
            var state = new ReadingState("story", null) { HistoryLimit = 2 };

            state.RestoreHistory(new[] { Line("a"), Line("b"), Line("c"), Line("d") });
            Assert.That(state.History.Select(e => e.Text), Is.EqualTo(new[] { "c", "d" }));

            state.RestoreHistory(null);
            Assert.That(state.History, Is.Empty);
        }

        [Test]
        public void LineRead_UsesScriptNameKey()
        {
            var log = new ReadLog(new MemoryReadLogStorage());
            var state = new ReadingState("story", log);

            state.MarkLineRead("start_1");

            Assert.That(log.IsRead("story:start_1"), Is.True);
            Assert.That(state.IsLineRead("start_1"), Is.True);
            Assert.That(new ReadingState("other", log).IsLineRead("start_1"), Is.False);
        }

        [Test]
        public void HistoryLimit_DefaultsTo100()
        {
            Assert.That(new ReadingState("s", null).HistoryLimit, Is.EqualTo(100));
        }

        [Test]
        public void NullEntries_AreIgnored()
        {
            var state = new ReadingState("s", null);

            state.AddHistory(null);
            state.RestoreHistory(new[] { Line("a"), null, Line("b") });

            Assert.That(state.History.Select(e => e.Text), Is.EqualTo(new[] { "a", "b" }));
        }

        [Test]
        public void RestoreHistory_FromItsOwnList_KeepsEntries()
        {
            var state = new ReadingState("s", null);
            state.AddHistory(Line("a"));

            state.RestoreHistory(state.History);

            Assert.That(state.History.Select(e => e.Text), Is.EqualTo(new[] { "a" }));
        }

        [Test]
        public void NullReadLog_NothingIsRead()
        {
            var state = new ReadingState("s", null);

            state.MarkLineRead("start_1");

            Assert.That(state.IsLineRead("start_1"), Is.False);
        }
    }
}
