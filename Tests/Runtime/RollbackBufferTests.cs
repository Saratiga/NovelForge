using System.Collections.Generic;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class RollbackBufferTests
    {
        private static StoryContext Context() => new();

        private static PlaybackSnapshot Snapshot(int pointer) =>
            new() { PointerIndex = pointer, CallStack = new int[0], CallFrames = new CallFrameSnapshot[0] };

        [Test]
        public void Capture_SamePointer_ReplacesTheTop()
        {
            var buffer = new RollbackBuffer();
            var context = Context();
            buffer.Capture(Snapshot(1), context);
            context.Variables.Set("x", 5d);

            buffer.Capture(Snapshot(1), context);

            Assert.That(buffer.Count, Is.EqualTo(1));
            Assert.That(buffer.Entries[0].Variables["x"], Is.EqualTo(5d));
        }

        [Test]
        public void Capture_OverCapacity_DropsTheOldest()
        {
            var buffer = new RollbackBuffer { Capacity = 2 };
            var context = Context();
            buffer.Capture(Snapshot(1), context);
            buffer.Capture(Snapshot(2), context);
            buffer.Capture(Snapshot(3), context);

            Assert.That(buffer.Count, Is.EqualTo(2));
            Assert.That(buffer.Entries[0].PointerIndex, Is.EqualTo(2));
        }

        [Test]
        public void Capture_DetachesVariablesAndScene()
        {
            var buffer = new RollbackBuffer();
            var context = Context();
            context.Variables.Set("items", new List<object> { 1d });

            buffer.Capture(Snapshot(1), context);
            ((List<object>)context.Variables.Export()["items"])[0] = 99d;
            context.Scene.Background = "park";

            Assert.That(((List<object>)buffer.Entries[0].Variables["items"])[0], Is.EqualTo(1d));
            Assert.That(buffer.Entries[0].Scene.Background, Is.Null);
        }

        [Test]
        public void TryRollback_RestingOnTheTop_ReturnsThePrevious()
        {
            var buffer = new RollbackBuffer();
            var context = Context();
            buffer.Capture(Snapshot(1), context);
            buffer.Capture(Snapshot(2), context);

            bool ok = buffer.TryRollback(2, out RollbackEntry entry);

            Assert.That(ok, Is.True);
            Assert.That(entry.PointerIndex, Is.EqualTo(1));
            Assert.That(buffer.Count, Is.EqualTo(1));
        }

        [Test]
        public void TryRollback_RestingOnTheOnlyEntry_Fails()
        {
            var buffer = new RollbackBuffer();
            buffer.Capture(Snapshot(1), Context());

            Assert.That(buffer.TryRollback(1, out _), Is.False);
            Assert.That(buffer.Count, Is.EqualTo(1), "a no-op back loses nothing");
        }

        [Test]
        public void TryRollback_MovedPastTheTop_ReshowsIt()
        {
            var buffer = new RollbackBuffer();
            var context = Context();
            buffer.Capture(Snapshot(1), context);
            buffer.Capture(Snapshot(2), context);

            bool ok = buffer.TryRollback(5, out RollbackEntry entry);

            Assert.That(ok, Is.True);
            Assert.That(entry.PointerIndex, Is.EqualTo(2), "the last point seen is re-shown");
            Assert.That(buffer.Count, Is.EqualTo(1), "and dropped, so the next back goes further");
        }

        [Test]
        public void TryRollback_ReturnsADetachedCopy()
        {
            var buffer = new RollbackBuffer();
            var context = Context();
            context.Variables.Set("items", new List<object> { 1d });
            buffer.Capture(Snapshot(1), context);
            context.Variables.Set("items", new List<object> { 2d });
            buffer.Capture(Snapshot(2), context);

            buffer.TryRollback(2, out RollbackEntry entry);
            ((List<object>)entry.Variables["items"])[0] = 99d;

            Assert.That(((List<object>)buffer.Entries[0].Variables["items"])[0], Is.EqualTo(1d));
        }

        [Test]
        public void TryRollback_Empty_Fails()
        {
            Assert.That(new RollbackBuffer().TryRollback(0, out _), Is.False);
        }

        [Test]
        public void CanRollback_TellsTheThreeCasesApart()
        {
            var buffer = new RollbackBuffer();
            var context = Context();
            Assert.That(buffer.CanRollback(0), Is.False, "empty");
            buffer.Capture(Snapshot(1), context);
            Assert.That(buffer.CanRollback(1), Is.False, "resting at the only entry");
            Assert.That(buffer.CanRollback(5), Is.True, "moved past it");
            buffer.Capture(Snapshot(2), context);
            Assert.That(buffer.CanRollback(2), Is.True);
        }
    }
}
