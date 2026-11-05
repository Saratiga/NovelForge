using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // Bigger dialogue text and taller buttons on physically small screens, where the 1080p
    // reference sizes would read too small. Sizes are in CanvasScaler reference pixels.
    public class LayoutProfile : MonoBehaviour
    {
        public const float CompactDiagonalInches = 7f;

        [Serializable]
        public struct Sizes
        {
            public float body;
            public float name;
            public float button;
        }

        // A scroll area's height in each profile: as tall as its rows, up to what the screen leaves.
        [Serializable]
        public struct AreaHeight
        {
            public LayoutElement element;
            public float normal;
            public float compact;
        }

        [SerializeField] internal AreaHeight[] heights = new AreaHeight[0];
        [SerializeField] internal TMP_Text bodyText;
        [SerializeField] internal TMP_Text nameText;
        // Every tap target. Buttons in a layout group get a preferred height; free-standing ones are resized.
        [SerializeField] internal LayoutElement[] buttons = new LayoutElement[0];
        // Other text read like the dialogue (the history rows), sized like its body.
        [SerializeField] internal TMP_Text[] readingTexts = new TMP_Text[0];
        [SerializeField] internal Sizes normal = new() { body = 34f, name = 30f, button = 84f };
        [SerializeField] internal Sizes compact = new() { body = 46f, name = 40f, button = 128f };

        private Vector2Int _appliedScreen;

        public bool Compact { get; private set; }

        public static bool IsCompact(float dpi, int screenWidth, int screenHeight, bool isMobilePlatform)
        {
            if (dpi <= 0f || screenWidth <= 0 || screenHeight <= 0)
                return isMobilePlatform;
            float diagonalInches = Mathf.Sqrt(screenWidth * screenWidth + screenHeight * screenHeight) / dpi;
            return diagonalInches < CompactDiagonalInches;
        }

        public void Configure(TMP_Text body, TMP_Text speakerName, LayoutElement[] buttons, TMP_Text[] readingTexts, Sizes normal, Sizes compact)
        {
            bodyText = body;
            nameText = speakerName;
            this.buttons = buttons ?? new LayoutElement[0];
            this.readingTexts = readingTexts ?? new TMP_Text[0];
            this.normal = normal;
            this.compact = compact;
            Apply();
        }

        private void Start() => Apply();

        private void Update()
        {
            if (Screen.width != _appliedScreen.x || Screen.height != _appliedScreen.y)
                Apply();
        }

        public void Apply()
        {
            if (Screen.width <= 0 || Screen.height <= 0)
                return;
            // On desktop the window can be any size, so the physical size comes from the display resolution.
            bool mobile = Application.isMobilePlatform;
            int width = mobile ? Screen.width : Screen.currentResolution.width;
            int height = mobile ? Screen.height : Screen.currentResolution.height;
            Compact = IsCompact(Screen.dpi, width, height, mobile);
            Sizes sizes = Compact ? compact : normal;
            if (bodyText != null)
                bodyText.fontSize = sizes.body;
            if (nameText != null)
                nameText.fontSize = sizes.name;
            foreach (TMP_Text text in readingTexts)
            {
                if (text != null)
                    text.fontSize = sizes.body;
            }
            foreach (LayoutElement button in buttons)
            {
                if (button == null)
                    continue;
                button.preferredHeight = sizes.button;
                if (button.transform.parent == null || button.transform.parent.GetComponent<LayoutGroup>() == null)
                {
                    var rect = (RectTransform)button.transform;
                    rect.sizeDelta = new Vector2(rect.sizeDelta.x, sizes.button);
                }
            }
            foreach (AreaHeight area in heights)
            {
                if (area.element != null)
                    area.element.preferredHeight = Compact ? area.compact : area.normal;
            }
            _appliedScreen = new Vector2Int(Screen.width, Screen.height);
        }
    }
}
