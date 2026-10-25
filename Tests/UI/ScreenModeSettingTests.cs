using NUnit.Framework;

namespace NovelForge.UI.Tests
{
    public class ScreenModeSettingTests
    {
        [TestCase(2560, 1440, 1920, 1080)]
        [TestCase(1920, 1080, 1440, 810)]
        [TestCase(1280, 1024, 960, 540)]
        [TestCase(3440, 1440, 2048, 1152)]
        public void WindowedSize_IsA16By9WindowThatFitsTheDisplay(int displayW, int displayH, int expectedW, int expectedH)
        {
            var (w, h) = ScreenModeSetting.WindowedSize(displayW, displayH);

            Assert.That((w, h), Is.EqualTo((expectedW, expectedH)));
        }
    }
}
