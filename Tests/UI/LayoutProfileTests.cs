using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class LayoutProfileTests
    {
        private static readonly LayoutProfile.Sizes Normal = new() { body = 20f, name = 18f, button = 50f };
        private static readonly LayoutProfile.Sizes Compact = new() { body = 30f, name = 28f, button = 90f };

        [Test]
        public void PhoneScreenIsCompact() =>
            Assert.That(LayoutProfile.IsCompact(400, 2400, 1080, true), Is.True);

        [Test]
        public void DesktopMonitorIsNotCompact() =>
            Assert.That(LayoutProfile.IsCompact(96, 1920, 1080, false), Is.False);

        [Test]
        public void UnknownDpiFallsBackToPlatform()
        {
            Assert.That(LayoutProfile.IsCompact(0, 1920, 1080, true), Is.True);
            Assert.That(LayoutProfile.IsCompact(0, 1920, 1080, false), Is.False);
        }

        [Test]
        public void ZeroScreenFallsBackToPlatform()
        {
            Assert.That(LayoutProfile.IsCompact(400, 0, 0, false), Is.False);
            Assert.That(LayoutProfile.IsCompact(400, 0, 0, true), Is.True);
        }

        [Test]
        public void AreaHeights_FollowTheProfile()
        {
            var root = new GameObject("Layout");
            try
            {
                var area = new GameObject("Area", typeof(RectTransform)).AddComponent<LayoutElement>();
                area.transform.SetParent(root.transform);
                var profile = root.AddComponent<LayoutProfile>();
                profile.heights = new[] { new LayoutProfile.AreaHeight { element = area, normal = 300f, compact = 500f } };

                profile.Apply();

                Assert.That(area.preferredHeight, Is.EqualTo(profile.Compact ? 500f : 300f));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Configure_AppliesTheSizesItIsGiven()
        {
            var root = new GameObject("Layout");
            try
            {
                var body = new GameObject("Body").AddComponent<TextMeshProUGUI>();
                body.transform.SetParent(root.transform);
                var speaker = new GameObject("Name").AddComponent<TextMeshProUGUI>();
                speaker.transform.SetParent(root.transform);
                var reading = new GameObject("Reading").AddComponent<TextMeshProUGUI>();
                reading.transform.SetParent(root.transform);
                var button = new GameObject("Button", typeof(RectTransform)).AddComponent<LayoutElement>();
                button.transform.SetParent(root.transform);

                var profile = root.AddComponent<LayoutProfile>();
                profile.Configure(body, speaker, new[] { button }, new TMP_Text[] { reading }, Normal, Compact);

                LayoutProfile.Sizes expected = profile.Compact ? Compact : Normal;
                Assert.That(body.fontSize, Is.EqualTo(expected.body));
                Assert.That(speaker.fontSize, Is.EqualTo(expected.name));
                Assert.That(reading.fontSize, Is.EqualTo(expected.body));
                Assert.That(button.preferredHeight, Is.EqualTo(expected.button));
                Assert.That(((RectTransform)button.transform).sizeDelta.y, Is.EqualTo(expected.button));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
