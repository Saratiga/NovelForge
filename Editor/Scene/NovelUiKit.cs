using System.Collections.Generic;
using System.Reflection;
using NovelForge.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.Editor
{
    // uGUI pieces in a theme's look. Object names are a contract: tests and tools find objects by them.
    public class NovelUiKit
    {
        private static readonly Color Clear = new(0f, 0f, 0f, 0f);

        public NovelUiKit(NovelTheme theme, NovelOrientation orientation = NovelOrientation.Landscape)
        {
            Theme = theme;
            Orientation = orientation;
            Metrics = NovelLayoutMetrics.For(orientation);
        }

        public NovelTheme Theme { get; }
        public NovelOrientation Orientation { get; }
        public NovelLayoutMetrics Metrics { get; }
        public float ButtonHeight => Orientation == NovelOrientation.Portrait ? Theme.portrait.button : Theme.normal.button;

        // Zero when a settings row keeps its caption beside its control.
        public float StackedRowHeight => Metrics.StackedCaptionHeight > 0f ? ButtonHeight + Metrics.StackedCaptionHeight : 0f;
        // The captions of the settings panel, which grow with the dialogue in the compact profile.
        internal List<TMP_Text> ReadingCaptions { get; } = new();
        // Settings rows are tap targets too, and the compact profile makes them taller.
        internal List<LayoutElement> SettingsRows { get; } = new();

        // A caption of the theme by its field name, tagged with the key it translates by.
        public CaptionText Caption(string field)
        {
            FieldInfo info = typeof(NovelCaptions).GetField(field, BindingFlags.Public | BindingFlags.Instance);
            if (info == null || info.FieldType != typeof(string))
                throw new System.ArgumentException($"NovelCaptions has no text field '{field}'.", nameof(field));
            return new CaptionText((string)info.GetValue(Theme.captions), "ui." + field);
        }

        // The text follows the player's language; what it holds now is its source text.
        public void Localize(TMP_Text text, string key)
        {
            var label = text.gameObject.AddComponent<LocalizedLabel>();
            label.key = key;
            label.sourceText = text.text;
        }

        public RectTransform Node(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        public static void Stretch(RectTransform rect, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void Anchor(RectTransform rect, Vector2 anchor, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        public Image Image(RectTransform rect, Color color, Sprite sprite = null)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            if (sprite != null)
            {
                image.sprite = sprite;
                image.type = UnityEngine.UI.Image.Type.Sliced;
            }
            return image;
        }

        public TMP_Text Text(string name, Transform parent, CaptionText text, float size, bool bold, Color color, TextAlignmentOptions alignment)
        {
            var tmp = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = text.Text ?? string.Empty;
            if (text.Key != null)
                Localize(tmp, text.Key);
            // Wide enough to read in a panel's column, which does not control widths; callers set their own size.
            tmp.rectTransform.sizeDelta = new Vector2(Metrics.TextWidth, size * 1.5f);
            TMP_FontAsset font = bold ? Theme.boldFont : Theme.bodyFont;
            if (font != null)
                tmp.font = font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            return tmp;
        }

        public TMP_Text BodyText(string name, Transform parent, CaptionText text, float size) =>
            Text(name, parent, text, size, false, Theme.paper, TextAlignmentOptions.Center);

        public Button Button(string name, Transform parent, CaptionText label)
        {
            Button button = IconButton(name, parent);
            TMP_Text text = BodyText("Label", button.transform, label, Metrics.LabelSize);
            Stretch(text.rectTransform, 16f, 0f, 16f, 0f);
            return button;
        }

        // A button in the theme's look with nothing on it.
        public Button IconButton(string name, Transform parent)
        {
            RectTransform rect = Node(name, parent);
            rect.sizeDelta = new Vector2(Metrics.ButtonWidth, ButtonHeight);
            Image image = Image(rect, Theme.buttonSprite != null ? Color.white : Theme.button, Theme.buttonSprite);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.4f, 1.4f, 1.4f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f);
            button.colors = colors;
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = ButtonHeight;
            return button;
        }

        // A full-screen button with no picture: a place to click.
        public Button ClearArea(string name, Transform parent)
        {
            RectTransform rect = Node(name, parent);
            Stretch(rect);
            Image image = Image(rect, Clear);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            return button;
        }

        // A small button for the row above the dialogue box: keyboard submit belongs to the story, not to it.
        public Button RowButton(string name, Transform parent, CaptionText label)
        {
            Button button = Button(name, parent, label);
            FitRowLabel(button.GetComponentInChildren<TMP_Text>());
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        private void FitRowLabel(TMP_Text text)
        {
            text.fontSize = Metrics.SmallLabelSize;
            if (Metrics.RowLabelMin <= 0f)
                return;
            text.enableAutoSizing = true;
            text.fontSizeMin = Metrics.RowLabelMin;
            text.fontSizeMax = Metrics.SmallLabelSize;
        }

        // A free-standing button in a corner of the parent, sized like the in-game menu button but wider.
        public Button CornerButton(string name, Transform parent, CaptionText label, Vector2 corner, Vector2 offset)
        {
            Button button = Button(name, parent, label);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(Metrics.CornerWidth, Metrics.CornerHeight);
            return button;
        }

        // A compact toggle in the button style: a bar in the accent colour under the label marks it on.
        public Toggle Toggle(string name, Transform parent, CaptionText label)
        {
            RectTransform rect = Node(name, parent);
            Image background = Image(rect, Theme.button);
            var toggle = rect.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = background;
            ColorBlock colors = toggle.colors;
            colors.highlightedColor = new Color(1.4f, 1.4f, 1.4f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            toggle.colors = colors;
            // Keyboard submit belongs to the story, not to a toggle left selected after a click.
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            RectTransform bar = Node("OnBar", rect);
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.sizeDelta = new Vector2(-24f, 6f);
            bar.anchoredPosition = new Vector2(0f, 6f);
            Image onBar = Image(bar, Theme.accent);
            onBar.raycastTarget = false;
            toggle.graphic = onBar;
            toggle.isOn = false;
            TMP_Text text = BodyText("Label", rect, label, Metrics.SmallLabelSize);
            FitRowLabel(text);
            Stretch(text.rectTransform, 8f, 0f, 8f, 0f);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 60f;
            return toggle;
        }

        public Toggle SettingsToggle(string name, Transform parent, CaptionText caption)
        {
            Toggle toggle = Toggle(name, parent, caption);
            ((RectTransform)toggle.transform).sizeDelta = new Vector2(Metrics.ToggleWidth, ButtonHeight);
            toggle.GetComponent<LayoutElement>().preferredHeight = ButtonHeight;
            SettingsRows.Add(toggle.GetComponent<LayoutElement>());
            TMP_Text label = toggle.GetComponentInChildren<TMP_Text>();
            label.fontSize = Metrics.LabelSize;
            ReadingCaptions.Add(label);
            return toggle;
        }

        // A settings row: the caption on the left, a 0..1 slider in the theme's colours on the right.
        public Slider SettingsSlider(string name, Transform parent, CaptionText caption)
        {
            RectTransform row = SettingsRow(name + "Row", parent, caption);
            var resources = new DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
            };
            GameObject sliderObject = DefaultControls.CreateSlider(resources);
            sliderObject.name = name + "Slider";
            var sliderRect = (RectTransform)sliderObject.transform;
            sliderRect.SetParent(row, false);
            PlaceSettingsControl(sliderRect);
            // The slider is as tall as a button and takes touches anywhere over that height (a clear image on its
            // root); the track inside stays thin. A drag anywhere on the row moves the handle.
            Image touchArea = Image(sliderRect, Clear);
            touchArea.raycastTarget = true;
            var slider = sliderObject.GetComponent<Slider>();
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            var track = (RectTransform)sliderObject.transform.Find("Background");
            track.GetComponent<Image>().color = Theme.button;
            track.anchorMin = new Vector2(0f, 0.42f);
            track.anchorMax = new Vector2(1f, 0.58f);
            var fillArea = (RectTransform)slider.fillRect.parent;
            fillArea.anchorMin = new Vector2(0f, 0.42f);
            fillArea.anchorMax = new Vector2(1f, 0.58f);
            slider.fillRect.GetComponent<Image>().color = Theme.accent;
            slider.handleRect.GetComponent<Image>().color = Theme.paper;
            var handleArea = (RectTransform)slider.handleRect.parent;
            handleArea.anchorMin = new Vector2(0f, 0.2f);
            handleArea.anchorMax = new Vector2(1f, 0.8f);
            handleArea.sizeDelta = new Vector2(-2f * Metrics.SliderHandleInset, handleArea.sizeDelta.y);
            slider.handleRect.sizeDelta = new Vector2(Metrics.SliderHandleWidth, 0f);
            return slider;
        }

        // A vertical scroll area for a panel's column: as tall as its content up to maxHeight, and it scrolls after that.
        // Returns the content; give it a layout group, and contentHeight says how tall that will be.
        public RectTransform Scroll(string name, string contentName, Transform parent, float width, float contentHeight, float maxHeight)
        {
            float height = Mathf.Clamp(contentHeight, 0f, maxHeight);
            RectTransform root = Node(name, parent);
            root.sizeDelta = new Vector2(width, height);
            root.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            RectTransform viewport = Node("Viewport", root);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            Image(viewport, Clear);
            scroll.viewport = viewport;
            RectTransform content = Node(contentName, viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            return content;
        }

        // A settings row: the caption on the left, a button on the right that shows a value it does not translate.
        public Button SettingsValueButton(string name, Transform parent, CaptionText caption, out GameObject rowObject, out TMP_Text value)
        {
            RectTransform row = SettingsRow(name + "Row", parent, caption);
            rowObject = row.gameObject;
            Button button = Button(name + "Button", row, string.Empty);
            PlaceSettingsControl((RectTransform)button.transform);
            value = button.GetComponentInChildren<TMP_Text>();
            return button;
        }

        // A control beside the caption, or under it when rows are stacked, as tall as a button.
        private void PlaceSettingsControl(RectTransform control)
        {
            bool stacked = StackedRowHeight > 0f;
            control.anchorMin = stacked ? Vector2.zero : new Vector2(0.52f, 0.5f);
            control.anchorMax = stacked ? new Vector2(1f, 0f) : new Vector2(1f, 0.5f);
            control.pivot = stacked ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
            control.anchoredPosition = Vector2.zero;
            control.sizeDelta = new Vector2(0f, ButtonHeight);
        }

        private RectTransform SettingsRow(string name, Transform parent, CaptionText caption)
        {
            bool stacked = StackedRowHeight > 0f;
            RectTransform row = Node(name, parent);
            row.sizeDelta = new Vector2(Metrics.RowWidth, stacked ? StackedRowHeight : ButtonHeight);
            var rowElement = row.gameObject.AddComponent<LayoutElement>();
            rowElement.preferredHeight = row.sizeDelta.y;
            // A stacked row holds its height; the profile sizes only the control in it.
            if (!stacked)
                SettingsRows.Add(rowElement);
            TMP_Text label = Text("Label", row, caption, Metrics.LabelSize, false, Theme.paper,
                stacked ? TextAlignmentOptions.BottomLeft : TextAlignmentOptions.Right);
            label.rectTransform.anchorMin = stacked ? new Vector2(0f, 0f) : new Vector2(0f, 0f);
            label.rectTransform.anchorMax = stacked ? new Vector2(1f, 1f) : new Vector2(0.5f, 1f);
            label.rectTransform.offsetMin = stacked ? new Vector2(0f, ButtonHeight + Metrics.StackedCaptionGap) : Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            ReadingCaptions.Add(label);
            return row;
        }

        public RectTransform Column(string name, Transform parent, Vector2 anchor)
        {
            RectTransform column = Node(name, parent);
            column.anchorMin = column.anchorMax = anchor;
            column.sizeDelta = new Vector2(Metrics.ColumnWidth, 0f);
            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = Metrics.ColumnGap;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            column.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return column;
        }

        // A panel: its background fills the screen, its column sits inside the safe area. Hidden until opened.
        public NovelPanel Panel(string name, Transform parent, CaptionText heading, bool opaque, out RectTransform column)
        {
            RectTransform root = Node(name, parent);
            Stretch(root);
            Color background = opaque ? new Color(Theme.ink.r, Theme.ink.g, Theme.ink.b, 1f) : Theme.dim;
            Image(root, Theme.panelSprite != null ? Color.white : background, Theme.panelSprite);
            RectTransform content = Node("Content", root);
            Stretch(content);
            content.gameObject.AddComponent<SafeAreaFitter>();
            column = Column("Column", content, new Vector2(0.5f, 0.5f));
            column.sizeDelta = new Vector2(Metrics.PanelColumnWidth, 0f);
            column.GetComponent<VerticalLayoutGroup>().childControlWidth = false;
            column.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            TMP_Text title = Text("Heading", column, heading, Theme.headingSize, true, Theme.paper, TextAlignmentOptions.Center);
            title.rectTransform.sizeDelta = new Vector2(Metrics.HeadingWidth, Metrics.HeadingHeight);
            title.gameObject.AddComponent<LayoutElement>().preferredHeight = Metrics.HeadingHeight;
            var panel = root.gameObject.AddComponent<NovelPanel>();
            root.gameObject.SetActive(false);
            return panel;
        }

        public Button CloseButton(NovelPanel panel, Transform column, CaptionText label)
        {
            Button close = Button("CloseButton", column, label);
            panel.closeButton = close;
            return close;
        }
    }
}
