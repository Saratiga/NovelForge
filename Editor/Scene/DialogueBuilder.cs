using NovelForge.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.Editor
{
    // Everything the player touches while reading: advance area, dialogue box, options, reading controls, history.
    internal static class DialogueBuilder
    {
        private const int OptionCount = 4;

        public class Result
        {
            public CanvasGroup StoryLayer;
            public CanvasGroup Chrome;
            public Button Advance;
            public Button Reveal;
            public DialoguePresenter Dialogue;
            public ChoiceView Choices;
            public ReadingControlsView ReadingControls;
            public QuickSaveControls QuickSave;
            public HistoryView History;
            public Button MenuButton;
            public Button HideUiButton;
            public LayoutElement ReadingRow;
            public TMP_Text NameText;
            public TMP_Text BodyText;
            public TMP_Text[] HistoryTexts;
        }

        public static Result Build(NovelUiKit kit, Transform gameplay, NovelSetup setup, StageBuilder.Result stage)
        {
            NovelTheme theme = kit.Theme;
            NovelCaptions captions = theme.captions;
            NovelLayoutMetrics metrics = kit.Metrics;

            // The flow disables this layer under a panel, so keyboard submit on a selected button cannot advance or choose behind it.
            RectTransform storyLayer = kit.Node("Story", gameplay);
            NovelUiKit.Stretch(storyLayer);
            var storyGroup = storyLayer.gameObject.AddComponent<CanvasGroup>();

            Button advance = kit.ClearArea("AdvanceArea", storyLayer);

            // What "hide interface" fades out: everything on the story layer except the advance area.
            RectTransform chrome = kit.Node("Chrome", storyLayer);
            NovelUiKit.Stretch(chrome);
            var chromeGroup = chrome.gameObject.AddComponent<CanvasGroup>();

            RectTransform box = kit.Node("DialogueBox", chrome);
            box.anchorMin = new Vector2(0f, 0f);
            box.anchorMax = new Vector2(1f, 0f);
            box.pivot = new Vector2(0.5f, 0f);
            box.sizeDelta = new Vector2(-2f * metrics.BoxSideMargin, metrics.BoxHeight);
            box.anchoredPosition = new Vector2(0f, metrics.BoxBottom);
            kit.Image(box, theme.panelSprite != null ? Color.white : theme.panel, theme.panelSprite).raycastTarget = false;
            RectTransform namePlate = kit.Node("NamePlate", box);
            namePlate.anchorMin = namePlate.anchorMax = new Vector2(0f, 1f);
            namePlate.pivot = new Vector2(0f, 0f);
            namePlate.anchoredPosition = new Vector2(metrics.NamePlateLeft, -metrics.NamePlateOverlap);
            namePlate.sizeDelta = metrics.NamePlateSize;
            kit.Image(namePlate, theme.button).raycastTarget = false;
            TMP_Text nameText = kit.Text("NameText", namePlate, "", theme.normal.name, true, theme.paper, TextAlignmentOptions.Left);
            NovelUiKit.Stretch(nameText.rectTransform, metrics.NameInset, 0f, metrics.NameInset, 0f);
            TMP_Text bodyText = kit.Text("BodyText", box, "", theme.normal.body, false, theme.paper, TextAlignmentOptions.TopLeft);
            NovelUiKit.Stretch(bodyText.rectTransform, metrics.BodyInsetSide, metrics.BodyInsetTop, metrics.BodyInsetSide, metrics.BodyInsetBottom);
            var dialogueBox = box.gameObject.AddComponent<DialogueBoxView>();
            dialogueBox.nameText = nameText;
            dialogueBox.namePlate = namePlate.gameObject;
            dialogueBox.bodyText = bodyText;
            dialogueBox.advanceButton = advance;

            var dialogue = new GameObject("Dialogue").AddComponent<DialoguePresenter>();
            dialogue.library = setup.characters;
            dialogue.dialogueBox = dialogueBox;
            dialogue.positionSlots = new DialoguePresenter.PositionSlot[StageBuilder.Positions.Length];
            for (int i = 0; i < StageBuilder.Positions.Length; i++)
                dialogue.positionSlots[i] = new DialoguePresenter.PositionSlot { position = StageBuilder.Positions[i], view = stage.Actors[i] };

            ChoiceView choices = BuildChoices(kit, chrome, captions);
            ReadingRow row = BuildReadingRow(kit, chrome, captions);

            var quickSave = kit.Node("QuickSave", chrome).gameObject.AddComponent<QuickSaveControls>();
            quickSave.quickSaveButton = row.QuickSave;
            quickSave.quickLoadButton = row.QuickLoad;
            quickSave.savedText = BuildSavedText(kit, chrome, captions);

            Button menuButton = kit.Button("MenuButton", chrome, kit.Caption(nameof(NovelCaptions.menu)));
            var menuRect = (RectTransform)menuButton.transform;
            menuRect.anchorMin = menuRect.anchorMax = menuRect.pivot = new Vector2(1f, 1f);
            menuRect.anchoredPosition = new Vector2(-metrics.TopMargin, -metrics.TopMargin);
            menuRect.sizeDelta = new Vector2(metrics.MenuWidth, metrics.TopButtonHeight);

            Button hideUi = BuildHideUiButton(kit, chrome);
            HistoryBuild history = BuildHistory(kit, chrome, setup, captions);

            var readingControls = row.Rect.gameObject.AddComponent<ReadingControlsView>();
            readingControls.autoToggle = row.Auto;
            readingControls.skipToggle = row.Skip;
            readingControls.historyButton = row.History;
            readingControls.rollbackButton = row.Rollback;
            readingControls.history = history.View;

            Button reveal = kit.ClearArea("RevealArea", storyLayer);
            reveal.gameObject.SetActive(false);

            return new Result
            {
                StoryLayer = storyGroup,
                Chrome = chromeGroup,
                Advance = advance,
                Reveal = reveal,
                Dialogue = dialogue,
                Choices = choices,
                ReadingControls = readingControls,
                QuickSave = quickSave,
                History = history.View,
                MenuButton = menuButton,
                HideUiButton = hideUi,
                ReadingRow = row.Rect.GetComponent<LayoutElement>(),
                NameText = nameText,
                BodyText = bodyText,
                HistoryTexts = history.Texts,
            };
        }

        private static ChoiceView BuildChoices(NovelUiKit kit, Transform chrome, NovelCaptions captions)
        {
            RectTransform choices = kit.Node("Choices", chrome);
            NovelUiKit.Stretch(choices);
            RectTransform blocker = kit.Node("ChoiceBlocker", choices);
            NovelUiKit.Stretch(blocker);
            kit.Image(blocker, new Color(0f, 0f, 0f, 0.35f));
            blocker.gameObject.AddComponent<ScreenFill>();
            RectTransform options = kit.Node("Options", choices);
            options.anchorMin = options.anchorMax = new Vector2(0.5f, kit.Metrics.OptionsAnchorY);
            options.sizeDelta = new Vector2(kit.Metrics.OptionsWidth, 0f);
            var layout = options.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = kit.Metrics.OptionsGap;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            options.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var buttons = new Button[OptionCount];
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i] = kit.Button("Option" + i, options, captions.option);
                buttons[i].gameObject.SetActive(false);
            }
            var view = choices.gameObject.AddComponent<ChoiceView>();
            view.optionButtons = buttons;
            view.blocker = blocker.gameObject;
            blocker.gameObject.SetActive(false);
            return view;
        }

        private struct ReadingRow
        {
            public RectTransform Rect;
            public Toggle Auto, Skip;
            public Button History, QuickSave, QuickLoad, Rollback;
        }

        // A chrome child after the choices, so the choice blocker does not cover it: history is most wanted at a
        // choice. Free-standing, so the compact profile grows its height (upwards).
        private static ReadingRow BuildReadingRow(NovelUiKit kit, Transform chrome, NovelCaptions captions)
        {
            RectTransform row = kit.Node("ReadingControls", chrome);
            row.anchorMin = row.anchorMax = new Vector2(kit.Metrics.RowAnchorX, 0f);
            row.pivot = new Vector2(kit.Metrics.RowAnchorX, 0f);
            row.anchoredPosition = new Vector2(-kit.Metrics.RowRight, kit.Metrics.RowBottom);
            row.sizeDelta = new Vector2(6 * kit.Metrics.RowButtonWidth + 5 * kit.Metrics.RowGap, kit.ButtonHeight);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = kit.ButtonHeight;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = kit.Metrics.RowGap;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            return new ReadingRow
            {
                Rect = row,
                Rollback = kit.RowButton("RollbackButton", row, kit.Caption(nameof(NovelCaptions.rollback))),
                Auto = kit.Toggle("AutoToggle", row, kit.Caption(nameof(NovelCaptions.auto))),
                Skip = kit.Toggle("SkipToggle", row, kit.Caption(nameof(NovelCaptions.skip))),
                History = kit.RowButton("HistoryButton", row, kit.Caption(nameof(NovelCaptions.history))),
                QuickSave = kit.RowButton("QuickSaveButton", row, kit.Caption(nameof(NovelCaptions.quickSave))),
                QuickLoad = kit.RowButton("QuickLoadButton", row, kit.Caption(nameof(NovelCaptions.quickLoad))),
            };
        }

        // The quick save note sits just above the row, right-aligned with it; it hides with the interface.
        private static TMP_Text BuildSavedText(NovelUiKit kit, Transform chrome, NovelCaptions captions)
        {
            TMP_Text saved = kit.Text("SavedText", chrome, kit.Caption(nameof(NovelCaptions.saved)), kit.Metrics.SavedSize, false, kit.Theme.paper, TextAlignmentOptions.Right);
            saved.rectTransform.anchorMin = saved.rectTransform.anchorMax = new Vector2(1f, 0f);
            saved.rectTransform.pivot = new Vector2(1f, 0f);
            saved.rectTransform.anchoredPosition = new Vector2(-kit.Metrics.RowRight, kit.Metrics.RowBottom + kit.ButtonHeight + kit.Metrics.SavedGap);
            saved.rectTransform.sizeDelta = kit.Metrics.SavedBox;
            saved.gameObject.SetActive(false);
            return saved;
        }

        // An eye drawn from two built-in circles, so the icon needs no art file.
        private static Button BuildHideUiButton(NovelUiKit kit, Transform chrome)
        {
            Button hideUi = kit.IconButton("HideUiButton", chrome);
            var rect = (RectTransform)hideUi.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            NovelLayoutMetrics metrics = kit.Metrics;
            rect.anchoredPosition = new Vector2(-metrics.TopMargin - metrics.MenuWidth - metrics.TopGap, -metrics.TopMargin);
            rect.sizeDelta = new Vector2(metrics.HideWidth, metrics.TopButtonHeight);  // about 48 dp wide on a 400 dpi phone
            Sprite circle = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            RectTransform eyeWhite = kit.Node("EyeWhite", rect);
            NovelUiKit.Anchor(eyeWhite, new Vector2(0.5f, 0.5f), metrics.EyeSize);
            kit.Image(eyeWhite, kit.Theme.paper).sprite = circle;
            RectTransform pupil = kit.Node("Pupil", eyeWhite);
            NovelUiKit.Anchor(pupil, new Vector2(0.5f, 0.5f), metrics.PupilSize);
            kit.Image(pupil, kit.Theme.ink).sprite = circle;
            foreach (Image part in rect.GetComponentsInChildren<Image>())
            {
                if (part.transform != rect)
                    part.raycastTarget = false;
            }
            return hideUi;
        }

        private struct HistoryBuild
        {
            public HistoryView View;
            public TMP_Text[] Texts;
        }

        // The last child of the chrome, so it covers the box, the options and the corner buttons, and blocks the
        // advance area under them. It hides with the rest of the interface.
        private static HistoryBuild BuildHistory(NovelUiKit kit, Transform chrome, NovelSetup setup, NovelCaptions captions)
        {
            NovelTheme theme = kit.Theme;
            NovelLayoutMetrics metrics = kit.Metrics;
            RectTransform root = kit.Node("History", chrome);
            NovelUiKit.Stretch(root);
            var view = root.gameObject.AddComponent<HistoryView>();
            RectTransform panel = kit.Node("Panel", root);
            NovelUiKit.Stretch(panel);
            // Nearly opaque: the line on screen and the controls under it would show through and mix with the list.
            RectTransform backdrop = kit.Node("Backdrop", panel);
            NovelUiKit.Stretch(backdrop);
            kit.Image(backdrop, new Color(theme.ink.r, theme.ink.g, theme.ink.b, 0.98f));
            backdrop.gameObject.AddComponent<ScreenFill>();
            TMP_Text heading = kit.Text("Heading", panel, kit.Caption(nameof(NovelCaptions.historyHeading)), theme.headingSize, true, theme.paper, TextAlignmentOptions.Center);
            heading.rectTransform.anchorMin = new Vector2(0f, 1f);
            heading.rectTransform.anchorMax = new Vector2(1f, 1f);
            heading.rectTransform.pivot = new Vector2(0.5f, 1f);
            heading.rectTransform.sizeDelta = new Vector2(0f, metrics.HistoryHeadingHeight);
            heading.rectTransform.anchoredPosition = new Vector2(0f, -metrics.HistoryHeadingTop);
            var scroll = panel.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            RectTransform viewport = kit.Node("Viewport", panel);
            NovelUiKit.Stretch(viewport, metrics.HistorySide, metrics.HistoryTop, metrics.HistorySide, metrics.HistoryBottom);
            viewport.gameObject.AddComponent<RectMask2D>();
            kit.Image(viewport, new Color(0f, 0f, 0f, 0f));
            scroll.viewport = viewport;
            RectTransform content = kit.Node("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;
            var contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.spacing = metrics.HistoryGap;
            contentLayout.childControlHeight = true;
            contentLayout.childControlWidth = true;
            contentLayout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            RectTransform entryRow = kit.Node("Entry", content);
            var entryLayout = entryRow.gameObject.AddComponent<VerticalLayoutGroup>();
            entryLayout.spacing = metrics.HistoryEntryGap;
            entryLayout.childControlHeight = true;
            entryLayout.childControlWidth = true;
            entryLayout.childForceExpandHeight = false;
            TMP_Text entryName = kit.Text("Name", entryRow, "", metrics.HistoryNameSize, true, theme.paper, TextAlignmentOptions.Left);
            TMP_Text entryBody = kit.Text("Body", entryRow, "", metrics.HistoryBodySize, false, theme.paper, TextAlignmentOptions.TopLeft);
            var entry = entryRow.gameObject.AddComponent<HistoryEntryView>();
            entry.nameText = entryName;
            entry.bodyText = entryBody;
            entry.choiceColor = theme.accent;
            entryRow.gameObject.SetActive(false);
            Button close = kit.Button("CloseButton", panel, kit.Caption(nameof(NovelCaptions.back)));
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-metrics.TopMargin, -metrics.TopMargin);
            closeRect.sizeDelta = new Vector2(metrics.MenuWidth, metrics.TopButtonHeight);
            close.navigation = new Navigation { mode = Navigation.Mode.None };
            view.panel = panel.gameObject;
            view.scroll = scroll;
            view.content = content;
            view.entryTemplate = entry;
            view.library = setup.characters;
            view.closeButton = close;
            panel.gameObject.SetActive(false);
            return new HistoryBuild { View = view, Texts = new[] { entryName, entryBody } };
        }
    }
}
