using UnityEngine;

namespace NovelForge.Editor
{
    // Every size the builders use, in canvas units, one set per orientation. Builders read these and hold no numbers of
    // their own, so a landscape scene and a portrait scene come from the same code.
    public class NovelLayoutMetrics
    {
        // Canvas
        public Vector2 CanvasReference;
        public float CanvasMatch;

        // Text of the kit
        public float LabelSize, SmallLabelSize, TextWidth;
        public float ColumnGap;

        // Dialogue box
        public float BoxHeight, BoxBottom, BoxSideMargin;
        public float BodyInsetSide, BodyInsetTop, BodyInsetBottom;
        public Vector2 NamePlateSize;
        public float NamePlateLeft, NamePlateOverlap, NameInset;

        // Reading row: on the box's top edge at the right, mirroring the name plate on the left.
        public float RowAnchorX, RowRight, RowBottom, RowButtonWidth, RowGap;
        // Above zero, row captions autosize down to this and may take two lines.
        public float RowLabelMin;

        // The note above the reading row after a quick save
        public float SavedSize, SavedGap;
        public Vector2 SavedBox;

        // Settings
        public float SliderHandleWidth;
        // How far the handle's travel stops short of each end of the slider.
        public float SliderHandleInset;
        // Above zero, a settings row holds its caption above its control, in this much height over the control, the gap included.
        public float StackedCaptionHeight;
        public float StackedCaptionGap;
        public float ButtonWidth;

        // Buttons at the top of the screen
        public float TopMargin, TopGap, MenuWidth, HideWidth, TopButtonHeight;
        public Vector2 EyeSize, PupilSize;

        // Options
        public float OptionsAnchorY, OptionsWidth, OptionsGap;

        // Title screen
        public float TitleWidth, TitleHeight, TitleY, SubtitleWidth, SubtitleHeight, SubtitleY, ColumnY, ColumnWidth;
        // Above zero, the title autosizes down to this.
        public float TitleMinSize;
        public float CornerWidth, CornerHeight, CornerGap, CornerMargin;

        // Panels
        public float PanelColumnWidth, HeadingWidth, HeadingHeight;
        public int SlotColumns;
        public Vector2 SlotSize;
        public float SlotGap;
        public Vector2 SlotPictureSize;
        public float SlotPictureLeft, SlotTextGap, SlotLabelBottom, SlotDateTop, SlotDateBottom, SlotInset;
        public float SlotLabelMin, SlotLabelMax, SlotDateSize;
        public float StatusWidth, StatusHeight, StatusSize;
        public int GalleryColumns;
        public Vector2 GalleryCell;
        public float GalleryGap, GalleryExtraWidth, GalleryLockedSize;
        public float RowWidth, ToggleWidth, SettingsRowGap;
        public float EndingRowHeight, EndingRowGap, EndingSize;
        public float ListMaxHeight, SettingsMaxHeight;
        public float ArrowWidth, ArrowMargin;

        // History
        public float HistorySide, HistoryTop, HistoryBottom, HistoryGap, HistoryEntryGap, HistoryNameSize, HistoryBodySize;
        public float HistoryHeadingHeight, HistoryHeadingTop;

        public static NovelLayoutMetrics For(NovelForge.UI.NovelOrientation orientation) =>
            orientation == NovelForge.UI.NovelOrientation.Portrait ? Portrait() : Landscape();

        // For the phones in the spec: the canvas is always 1080 wide, and tall enough for at least 1920 on a 16:9 phone. On a
        // phone 360 wide, 3 units are one dp.
        public static NovelLayoutMetrics Portrait()
        {
            const float boxHeight = 560f, boxBottom = 24f, button = 144f;
            const float namePlateHeight = 84f, overlap = 12f, gap = 12f;
            return new NovelLayoutMetrics
            {
                CanvasReference = new Vector2(1080f, 2400f),
                CanvasMatch = 0f,
                LabelSize = 44f,
                SmallLabelSize = 36f,
                TextWidth = 984f,
                ColumnGap = 18f,
                BoxHeight = boxHeight,
                BoxBottom = boxBottom,
                BoxSideMargin = 24f,
                BodyInsetSide = 48f,
                BodyInsetTop = 88f,
                BodyInsetBottom = 32f,
                NamePlateSize = new Vector2(480f, namePlateHeight),
                NamePlateLeft = 24f,
                NamePlateOverlap = overlap,
                NameInset = 24f,
                SavedSize = 38f,
                SavedGap = 8f,
                SavedBox = new Vector2(480f, 60f),
                SliderHandleWidth = 84f,
                SliderHandleInset = 42f,
                StackedCaptionHeight = 72f,
                StackedCaptionGap = 8f,
                ButtonWidth = 760f,
                RowAnchorX = 0.5f,
                RowRight = 0f,
                // Above the name plate, which stands on the box's top edge.
                RowBottom = boxBottom + boxHeight - overlap + namePlateHeight + gap,
                // Six buttons in the row: 6 * 160 + 5 * 8 = 1000 units, inside the 1080-wide canvas.
                RowButtonWidth = 160f,
                RowGap = 8f,
                RowLabelMin = 28f,
                TopMargin = 24f,
                TopGap = 16f,
                MenuWidth = 216f,
                HideWidth = button,
                TopButtonHeight = button,
                EyeSize = new Vector2(84f, 44f),
                PupilSize = new Vector2(32f, 32f),
                OptionsAnchorY = 0.68f,
                OptionsWidth = 984f,
                OptionsGap = 16f,
                TitleWidth = 984f,
                TitleHeight = 300f,
                TitleY = 0.8f,
                TitleMinSize = 72f,
                SubtitleWidth = 984f,
                SubtitleHeight = 72f,
                SubtitleY = 0.68f,
                ColumnY = 0.42f,
                ColumnWidth = 760f,
                CornerWidth = 330f,
                CornerHeight = button,
                CornerGap = 21f,
                CornerMargin = 24f,
                PanelColumnWidth = 1032f,
                HeadingWidth = 984f,
                HeadingHeight = 96f,
                SlotColumns = 1,
                SlotSize = new Vector2(984f, 176f),
                SlotGap = 16f,
                SlotPictureSize = new Vector2(250f, 141f),
                SlotPictureLeft = 16f,
                SlotTextGap = 16f,
                SlotLabelBottom = 72f,
                SlotDateTop = 104f,
                SlotDateBottom = 16f,
                SlotInset = 12f,
                SlotLabelMin = 32f,
                SlotLabelMax = 44f,
                SlotDateSize = 34f,
                StatusWidth = 984f,
                StatusHeight = 96f,
                StatusSize = 38f,
                GalleryColumns = 2,
                GalleryCell = new Vector2(480f, 270f),
                GalleryGap = 24f,
                GalleryExtraWidth = 0f,
                GalleryLockedSize = 48f,
                RowWidth = 984f,
                ToggleWidth = 984f,
                SettingsRowGap = 18f,
                EndingRowHeight = 96f,
                EndingRowGap = 18f,
                EndingSize = 44f,
                // On the shortest phone, 16:9 with a notch: 1747 units, less heading, status, back button and gaps.
                ListMaxHeight = 1300f,
                SettingsMaxHeight = 1400f,
                ArrowWidth = button,
                ArrowMargin = 12f,
                HistorySide = 48f,
                HistoryTop = 200f,
                HistoryBottom = 48f,
                HistoryGap = 28f,
                HistoryEntryGap = 6f,
                HistoryNameSize = 42f,
                HistoryBodySize = 48f,
                HistoryHeadingHeight = 96f,
                HistoryHeadingTop = 48f,
            };
        }

        public static NovelLayoutMetrics Landscape()
        {
            const float boxHeight = 300f, boxBottom = 24f;
            return new NovelLayoutMetrics
            {
                CanvasReference = new Vector2(1920f, 1080f),
                CanvasMatch = 0.5f,
                LabelSize = 32f,
                SmallLabelSize = 26f,
                TextWidth = 1000f,
                ColumnGap = 18f,
                BoxHeight = boxHeight,
                BoxBottom = boxBottom,
                BoxSideMargin = 40f,
                BodyInsetSide = 60f,
                BodyInsetTop = 64f,
                BodyInsetBottom = 28f,
                NamePlateSize = new Vector2(360f, 60f),
                NamePlateLeft = 40f,
                NamePlateOverlap = 12f,
                NameInset = 24f,
                SavedSize = 28f,
                SavedGap = 8f,
                SavedBox = new Vector2(400f, 44f),
                SliderHandleWidth = 56f,
                SliderHandleInset = 10f,
                ButtonWidth = 520f,
                RowAnchorX = 1f,
                RowRight = 80f,
                RowBottom = boxBottom + boxHeight - 12f,
                RowButtonWidth = 200f,
                RowGap = 12f,
                TopMargin = 32f,
                TopGap = 20f,
                MenuWidth = 180f,
                HideWidth = 120f,
                TopButtonHeight = 72f,
                EyeSize = new Vector2(56f, 30f),
                PupilSize = new Vector2(22f, 22f),
                OptionsAnchorY = 0.55f,
                OptionsWidth = 1100f,
                OptionsGap = 20f,
                TitleWidth = 1400f,
                TitleHeight = 180f,
                TitleY = 0.72f,
                SubtitleWidth = 1000f,
                SubtitleHeight = 60f,
                SubtitleY = 0.6f,
                ColumnY = 0.32f,
                ColumnWidth = 560f,
                CornerWidth = 280f,
                CornerHeight = 72f,
                CornerGap = 20f,
                CornerMargin = 32f,
                PanelColumnWidth = 1400f,
                HeadingWidth = 1000f,
                HeadingHeight = 80f,
                SlotColumns = 3,
                SlotSize = new Vector2(440f, 140f),
                SlotGap = 24f,
                SlotPictureSize = new Vector2(208f, 117f),
                SlotPictureLeft = 12f,
                SlotTextGap = 12f,
                SlotLabelBottom = 64f,
                SlotDateTop = 76f,
                SlotDateBottom = 16f,
                SlotInset = 12f,
                SlotLabelMin = 24f,
                SlotLabelMax = 32f,
                SlotDateSize = 24f,
                StatusWidth = 1000f,
                StatusHeight = 48f,
                StatusSize = 30f,
                GalleryColumns = 4,
                GalleryCell = new Vector2(320f, 180f),
                GalleryGap = 24f,
                GalleryExtraWidth = 16f,
                GalleryLockedSize = 40f,
                RowWidth = 1000f,
                ToggleWidth = 640f,
                SettingsRowGap = 18f,
                EndingRowHeight = 72f,
                EndingRowGap = 18f,
                EndingSize = 44f,
                // What is left of a 20:9 phone's height under the heading and over the back button, in the compact profile.
                ListMaxHeight = 640f,
                // Heading, back button and gaps leave this on a 20:9 phone in the compact profile.
                SettingsMaxHeight = 720f,
                ArrowWidth = 120f,
                ArrowMargin = 24f,
                HistorySide = 160f,
                HistoryTop = 140f,
                HistoryBottom = 140f,
                HistoryGap = 24f,
                HistoryEntryGap = 4f,
                HistoryNameSize = 30f,
                HistoryBodySize = 30f,
                HistoryHeadingHeight = 80f,
                HistoryHeadingTop = 32f,
            };
        }
    }
}
