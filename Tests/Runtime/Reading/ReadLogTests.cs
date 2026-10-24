using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ReadLogTests
    {
        [Test]
        public void Flush_WritesOnlyWhenDirty()
        {
            var storage = new MemoryReadLogStorage { Initial = new[] { "a" } };
            var log = new ReadLog(storage);

            log.Flush();
            Assert.That(storage.Saves, Is.Empty);

            log.MarkRead("b");
            log.Flush();
            Assert.That(storage.Saves.Count, Is.EqualTo(1));
            Assert.That(storage.Saves[0], Is.EquivalentTo(new[] { "a", "b" }));

            log.Flush();
            Assert.That(storage.Saves.Count, Is.EqualTo(1));
        }

        [Test]
        public void MarkingAlreadyReadKey_IsNotDirty()
        {
            var storage = new MemoryReadLogStorage { Initial = new[] { "a" } };
            var log = new ReadLog(storage);

            log.MarkRead("a");
            log.Flush();

            Assert.That(storage.Saves, Is.Empty);
            Assert.That(log.IsRead("a"), Is.True);
        }

        [Test]
        public void AutoFlush_Every20NewMarks()
        {
            var storage = new MemoryReadLogStorage();
            var log = new ReadLog(storage);

            for (int i = 1; i <= 19; i++)
                log.MarkRead("k" + i);
            Assert.That(storage.Saves, Is.Empty);

            log.MarkRead("k20");
            Assert.That(storage.Saves.Count, Is.EqualTo(1));

            for (int i = 21; i <= 40; i++)
                log.MarkRead("k" + i);
            Assert.That(storage.Saves.Count, Is.EqualTo(2));
        }
    }
}
