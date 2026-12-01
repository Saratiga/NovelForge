using NUnit.Framework;
using NovelForge.UI;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class TextEffectAnimationTests
    {
        [Test]
        public void Wave_ChangesWithTimeAndCharIndex_AndIsVertical()
        {
            var a = TextEffectAnimation.Sample("wave", 0, 0f, 100f);
            var b = TextEffectAnimation.Sample("wave", 0, 0.5f, 100f);
            var c = TextEffectAnimation.Sample("wave", 1, 0f, 100f);

            Assert.That(a.x, Is.EqualTo(0f));
            Assert.That(a.y, Is.Not.EqualTo(b.y));
            Assert.That(a.y, Is.Not.EqualTo(c.y));
        }

        [Test]
        public void Shake_IsDeterministic_AndHasBothAxes()
        {
            var a = TextEffectAnimation.Sample("shake", 3, 0.7f, 100f);
            var b = TextEffectAnimation.Sample("shake", 3, 0.7f, 100f);

            Assert.That(a, Is.EqualTo(b));
            Assert.That(a.x, Is.Not.EqualTo(0f));
            Assert.That(a.y, Is.Not.EqualTo(0f));
        }

        [Test]
        public void UnknownName_ReturnsZero()
        {
            Assert.That(TextEffectAnimation.Sample("nope", 0, 0f, 100f), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void AmplitudeScalesWithFontSize()
        {
            Assert.That(TextEffectAnimation.Sample("wave", 0, 0.5f, 200f).y,
                Is.EqualTo(TextEffectAnimation.Sample("wave", 0, 0.5f, 100f).y * 2f).Within(1e-4f));
        }
    }
}
