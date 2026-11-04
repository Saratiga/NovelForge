using NUnit.Framework;

namespace NovelForge.UI.Tests
{
    public class StageLayoutTests
    {
        private const float Tolerance = 1e-4f;

        [TestCase(4f / 3)]
        [TestCase(16f / 9)]
        [TestCase(19.5f / 9)]
        [TestCase(21f / 9)]
        public void WideBackgroundCoversFrom4x3To21x9AtFullHeight(float aspect)
        {
            Assert.That(StageLayout.CoverOrthoSize(aspect, 25.6f, 10.8f), Is.EqualTo(5.4f).Within(Tolerance));
        }

        [TestCase(16f / 9)]
        [TestCase(3f / 4)]
        public void ShakeOrthoSize_LeavesEdgesOffScreen(float aspect)
        {
            const float ortho = 5f, amplitude = 0.2f;

            float zoomed = StageLayout.ShakeOrthoSize(ortho, amplitude, aspect);

            Assert.That(zoomed + amplitude, Is.LessThanOrEqualTo(ortho + Tolerance));
            Assert.That(zoomed * aspect + amplitude, Is.LessThanOrEqualTo(ortho * aspect + Tolerance));
            Assert.That(zoomed, Is.GreaterThan(4f));
        }

        [Test]
        public void UltraWideZoomsInToKeepCoverage()
        {
            Assert.That(StageLayout.CoverOrthoSize(32f / 9, 25.6f, 10.8f), Is.EqualTo(3.6f).Within(Tolerance));
        }

        [TestCase(0f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void UnusableAspectIsRejected(float aspect) =>
            Assert.That(StageLayout.IsUsableAspect(aspect), Is.False);

        [Test]
        public void CoverScaleFillsTheVisibleArea()
        {
            Assert.That(StageLayout.CoverScale(19.2f, 10.8f, 14.4f, 10.8f), Is.EqualTo(1f).Within(Tolerance));
            Assert.That(StageLayout.CoverScale(19.2f, 10.8f, 25.2f, 10.8f), Is.EqualTo(1.3125f).Within(Tolerance));
        }

        [Test]
        public void SlotXIsAFractionOfVisibleWidth()
        {
            Assert.That(StageLayout.SlotX(0.22f, 5.4f, 16f / 9), Is.EqualTo(-5.376f).Within(Tolerance));
            Assert.That(StageLayout.SlotX(0.5f, 5.4f, 21f / 9), Is.EqualTo(0f).Within(Tolerance));
        }
    }
}
