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
        public float RowRight, RowBottom, RowButtonWidth, RowGap;

        // Buttons at the top of the screen
        public float TopMargin, TopGap, MenuWidth, HideWidth, TopButtonHeight;
        public Vector2 EyeSize, PupilSize;

        // Options
        public float OptionsAnchorY, OptionsWidth, OptionsGap;

        // Title screen
        public float TitleWidth, TitleHeight, TitleY, SubtitleWidth, SubtitleHeight, SubtitleY, ColumnY, ColumnWidth;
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
