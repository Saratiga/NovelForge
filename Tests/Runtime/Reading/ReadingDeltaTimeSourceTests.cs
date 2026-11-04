using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ReadingDeltaTimeSourceTests
    {
        [Test]
        public void InstantReturnsHugeStepInAnyMode()
        {
            var source = new ReadingDeltaTimeSource(new FakeDeltaTimeSource { DeltaTime = 0.016f }) { Instant = true };

            Assert.That(source.DeltaTime, Is.EqualTo(ReadingDeltaTimeSource.SkipStep));

            source.Instant = false;
            Assert.That(source.DeltaTime, Is.EqualTo(0.016f));
        }

        [Test]
        public void SkipReturnsHugeStep()
        {
            var source = new ReadingDeltaTimeSource(new FakeDeltaTimeSource { DeltaTime = 0.016f });
            var state = new ReadingState("s", null);

            Assert.That(source.DeltaTime, Is.EqualTo(0.016f), "no state");

            source.State = state;
            Assert.That(source.DeltaTime, Is.EqualTo(0.016f), "normal");

            state.Mode = ReadingMode.Skip;
            Assert.That(source.DeltaTime, Is.EqualTo(float.MaxValue / 4));
            Assert.That(float.IsInfinity(0.3f + source.DeltaTime), Is.False);
        }
    }
}
