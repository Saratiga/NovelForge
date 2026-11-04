using UnityEngine;

namespace NovelForge.UI
{
    // Pure layout math for the world-space stage (backgrounds, CG, actors), in world units.
    public static class StageLayout
    {
        // Zero (minimized window), NaN and infinite aspects come from degenerate viewports; layout skips them.
        public static bool IsUsableAspect(float aspect) => aspect > 0f && !float.IsInfinity(aspect);

        // Largest orthographic size at which a bgWidth x bgHeight background still covers the screen.
        public static float CoverOrthoSize(float aspect, float bgWidthUnits, float bgHeightUnits) =>
            Mathf.Min(bgHeightUnits / 2f, bgWidthUnits / (2f * aspect));

        // Uniform scale that makes a sprite fill the visible area, cropping whichever side overflows.
        public static float CoverScale(float spriteWidth, float spriteHeight, float visibleWidth, float visibleHeight) =>
            Mathf.Max(visibleWidth / spriteWidth, visibleHeight / spriteHeight);

        // World x of an actor slot placed at a fraction (0 = left edge, 1 = right edge) of the visible width.
        public static float SlotX(float fraction, float orthoSize, float aspect) =>
            (fraction - 0.5f) * 2f * orthoSize * aspect;

        // The zoomed-in size at which a camera moved by up to amplitude in any direction still shows only what orthoSize shows.
        public static float ShakeOrthoSize(float orthoSize, float amplitude, float aspect) =>
            orthoSize - amplitude * Mathf.Max(1f, 1f / aspect);
    }
}
