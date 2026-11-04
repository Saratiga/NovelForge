using NUnit.Framework;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class SafeAreaFitterTests
    {
        [Test]
        public void EmptySafeAreaMeansFullScreen()
        {
            var (min, max) = SafeAreaFitter.ToAnchors(new Rect(0, 0, 0, 0), 2400, 1080);
            Assert.That(min, Is.EqualTo(Vector2.zero));
            Assert.That(max, Is.EqualTo(Vector2.one));
        }

        [Test]
        public void SafeAreaOutsideScreenIsClamped()
        {
            var (min, max) = SafeAreaFitter.ToAnchors(new Rect(-50, 0, 2500, 1200), 2400, 1080);
            Assert.That(min, Is.EqualTo(Vector2.zero));
            Assert.That(max, Is.EqualTo(Vector2.one));
        }

        [Test]
        public void ZeroScreenGivesFullScreenAnchors()
        {
            var (min, max) = SafeAreaFitter.ToAnchors(new Rect(0, 0, 100, 100), 0, 0);
            Assert.That(min, Is.EqualTo(Vector2.zero));
            Assert.That(max, Is.EqualTo(Vector2.one));
        }

        [Test]
        public void SafeAreaBecomesNormalizedAnchors()
        {
            var (min, max) = SafeAreaFitter.ToAnchors(new Rect(100, 0, 2200, 1080), 2400, 1080);
            Assert.That(min.x, Is.EqualTo(0.041667f).Within(1e-4f));
            Assert.That(min.y, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(max.x, Is.EqualTo(0.958333f).Within(1e-4f));
            Assert.That(max.y, Is.EqualTo(1f).Within(1e-4f));
        }
    }
}
