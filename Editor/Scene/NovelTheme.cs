using NovelForge.UI;
using TMPro;
using UnityEngine;

namespace NovelForge.Editor
{
    // The look of a generated scene. Change it and run NovelForge → Rebuild Scene.
    [CreateAssetMenu(menuName = "NovelForge/Novel Theme", fileName = "Novel Theme")]
    public class NovelTheme : ScriptableObject
    {
        [Header("Colours")]
        public Color ink = new(0.06f, 0.06f, 0.08f);
        public Color paper = new(0.93f, 0.93f, 0.93f);
        public Color muted = new(0.55f, 0.55f, 0.55f);
        public Color accent = new(0.82f, 0.63f, 0.25f);
        public Color button = new(0.14f, 0.14f, 0.17f);
        public Color panel = new(0f, 0f, 0f, 0.82f);
        public Color dim = new(0f, 0f, 0f, 0.7f);

        [Header("Fonts (the default TMP font has no Cyrillic)")]
        public TMP_FontAsset bodyFont;
        public TMP_FontAsset boldFont;

        [Header("Sizes")]
        public LayoutProfile.Sizes normal = new() { body = 34f, name = 30f, button = 84f };
        public LayoutProfile.Sizes compact = new() { body = 46f, name = 40f, button = 128f };
        [Tooltip("In a portrait novel both profiles use these. Width is always 1080 units, so 144 is 48 dp on a phone 360 wide.")]
        public LayoutProfile.Sizes portrait = new() { body = 48f, name = 42f, button = 144f };
        public float headingSize = 56f;
        public float titleSize = 132f;
        public float subtitleSize = 40f;

        [Header("Optional sprites: a solid colour without one")]
        public Sprite titleBackground;
        public Sprite buttonSprite;
        public Sprite panelSprite;

        public NovelCaptions captions = NovelCaptions.English();
    }
}
