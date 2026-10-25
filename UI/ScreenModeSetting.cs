using UnityEngine;

namespace NovelForge.UI
{
    // Full screen or a window on desktop builds. Changing only Screen.fullScreenMode keeps the current resolution,
    // which gives a monitor-sized window or a stretched small image, so the size is set too. Elsewhere (Android,
    // the Editor) it does nothing.
    public static class ScreenModeSetting
    {
        // A 16:9 window at 75% of the display width, shrunk to 80% of its height on very wide displays.
        public static (int Width, int Height) WindowedSize(int displayWidth, int displayHeight)
        {
            float width = displayWidth * 0.75f;
            float height = width * 9f / 16f;
            if (height > displayHeight * 0.8f)
            {
                height = displayHeight * 0.8f;
                width = height * 16f / 9f;
            }
            return (Mathf.RoundToInt(width), Mathf.RoundToInt(height));
        }

        public static bool IsFullScreen => Screen.fullScreenMode != FullScreenMode.Windowed;

        public static void Apply(bool fullScreen)
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (fullScreen == IsFullScreen)
                return;
            int displayWidth = Display.main.systemWidth, displayHeight = Display.main.systemHeight;
            if (fullScreen)
            {
                Screen.SetResolution(displayWidth, displayHeight, FullScreenMode.FullScreenWindow);
            }
            else
            {
                var (width, height) = WindowedSize(displayWidth, displayHeight);
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
            }
#endif
        }
    }
}
