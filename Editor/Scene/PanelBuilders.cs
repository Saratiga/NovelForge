using System.Collections.Generic;
using NovelForge.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.Editor
{
    // The screens over the title and the story: pause menu, save/load, settings, endings, gallery.
    internal static class PanelBuilders
    {
        public class Menu
        {
            public NovelPanel Panel;
            public RectTransform Column;
            public Button Save, Load, Settings, Title;
        }

        // The buttons wait for the panels an opener needs; the caller wires them.
        public static Menu BuildMenu(NovelUiKit kit, Transform root)
        {
            NovelPanel panel = kit.Panel("Menu", root, kit.Caption(nameof(NovelCaptions.pauseHeading)), false, out RectTransform column);
            var menu = new Menu
            {
                Panel = panel,
                Column = column,
                Save = kit.Button("SaveButton", column, kit.Caption(nameof(NovelCaptions.save))),
                Load = kit.Button("LoadButton", column, kit.Caption(nameof(NovelCaptions.load))),
                Settings = kit.Button("SettingsButton", column, kit.Caption(nameof(NovelCaptions.settings))),
                Title = kit.Button("TitleButton", column, kit.Caption(nameof(NovelCaptions.toTitle))),
            };
            kit.CloseButton(panel, column, kit.Caption(nameof(NovelCaptions.resume)));
            return menu;
        }

        public static (NovelPanel Panel, SaveLoadView View, string[] ManualSlots) BuildSaveLoad(NovelUiKit kit, Transform root, NovelSetup setup)
        {
            NovelCaptions captions = kit.Theme.captions;
            NovelPanel panel = kit.Panel("SaveLoad", root, kit.Caption(nameof(NovelCaptions.saveLoadHeading)), false, out RectTransform column);

            // Autosave and quicksave first (load only), then the manual slots.
            var cells = new List<(string Id, string Name, bool LoadOnly)>
            {
                (NovelFlow.AutoSlotId, "AutoSlot", true),
                (NovelFlow.QuickSlotId, "QuickSlot", true),
            };
            var manual = new string[setup.manualSlots];
            for (int i = 0; i < manual.Length; i++)
            {
                manual[i] = "slot-" + i;
                cells.Add((manual[i], "Slot" + i, false));
            }

            NovelLayoutMetrics metrics = kit.Metrics;
            int rows = (cells.Count + metrics.SlotColumns - 1) / metrics.SlotColumns;
            float rowsHeight = rows * metrics.SlotSize.y + (rows - 1) * metrics.SlotGap;
            RectTransform grid = kit.Scroll("SlotsScroll", "Slots", column, metrics.SlotColumns * metrics.SlotSize.x + (metrics.SlotColumns - 1) * metrics.SlotGap, rowsHeight, metrics.ListMaxHeight);
            var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.cellSize = metrics.SlotSize;
            layout.spacing = new Vector2(metrics.SlotGap, metrics.SlotGap);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = metrics.SlotColumns;
            grid.gameObject.AddComponent<LayoutElement>().preferredHeight = rowsHeight;

            var view = panel.gameObject.AddComponent<SaveLoadView>();
            view.slots = new SaveLoadView.SlotUI[cells.Count];
            for (int i = 0; i < cells.Count; i++)
                view.slots[i] = BuildSlot(kit, grid, cells[i].Id, cells[i].Name, cells[i].LoadOnly);

            TMP_Text status = kit.Text("StatusText", column, "", metrics.StatusSize, false, kit.Theme.accent, TextAlignmentOptions.Center);
            status.rectTransform.sizeDelta = new Vector2(metrics.StatusWidth, metrics.StatusHeight);
            status.gameObject.AddComponent<LayoutElement>().preferredHeight = metrics.StatusHeight;
            view.statusText = status;
            view.texts = captions.saveLoad;
            kit.CloseButton(panel, column, kit.Caption(nameof(NovelCaptions.back)));
            return (panel, view, manual);
        }

        // A stage picture on the left, the slot name and the date beside it.
        private static SaveLoadView.SlotUI BuildSlot(NovelUiKit kit, Transform grid, string id, string name, bool loadOnly)
        {
            NovelLayoutMetrics metrics = kit.Metrics;
            Button button = kit.Button(name, grid, kit.Theme.captions.saveLoad.empty);
            RawImage thumbnail = kit.Node(name + "Thumbnail", button.transform).gameObject.AddComponent<RawImage>();
            thumbnail.raycastTarget = false;
            RectTransform picture = thumbnail.rectTransform;
            picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0f, 0.5f);
            picture.anchoredPosition = new Vector2(metrics.SlotPictureLeft, 0f);
            picture.sizeDelta = metrics.SlotPictureSize;
            thumbnail.gameObject.SetActive(false);
            TMP_Text label = button.GetComponentInChildren<TMP_Text>();
            float textLeft = metrics.SlotPictureLeft + metrics.SlotPictureSize.x + metrics.SlotTextGap;
            NovelUiKit.Stretch(label.rectTransform, textLeft, metrics.SlotInset, metrics.SlotInset, metrics.SlotLabelBottom);
            // A long slot name takes two lines beside the picture rather than shrinking out of reach.
            label.enableAutoSizing = true;
            label.fontSizeMin = metrics.SlotLabelMin;
            label.fontSizeMax = metrics.SlotLabelMax;
            TMP_Text date = kit.BodyText(name + "Date", button.transform, "", metrics.SlotDateSize);
            NovelUiKit.Stretch(date.rectTransform, textLeft, metrics.SlotDateTop, metrics.SlotInset, metrics.SlotDateBottom);
            return new SaveLoadView.SlotUI { slotId = id, button = button, label = label, date = date, thumbnail = thumbnail, loadOnly = loadOnly };
        }

        public static (NovelPanel Panel, SettingsView View, LayoutProfile.AreaHeight Rows) BuildSettings(NovelUiKit kit, Transform root, NovelSetup setup)
        {
            NovelPanel panel = kit.Panel("Settings", root, kit.Caption(nameof(NovelCaptions.settingsHeading)), true, out RectTransform column);
            bool withLanguages = setup.languages != null && setup.languages.Length > 0;
            // A portrait novel has no full screen toggle: full screen on a wide monitor has no room for its layout.
            bool portrait = kit.Orientation == NovelOrientation.Portrait;
            int toggles = portrait ? 1 : 2;
            int count = 5 + toggles + (withLanguages ? 1 : 0);
            NovelLayoutMetrics metrics = kit.Metrics;
            // Toggles are one button tall; the others are as tall as the stacked row, or a button if rows are not stacked.
            float RowsHeight(float button) => (kit.StackedRowHeight > 0f ? (count - toggles) * kit.StackedRowHeight + toggles * button : count * button)
                + (count - 1) * metrics.SettingsRowGap;
            float normal = Mathf.Min(RowsHeight(kit.ButtonHeight), metrics.SettingsMaxHeight);
            RectTransform rows = kit.Scroll("SettingsScroll", "SettingsRows", column, metrics.RowWidth, normal, metrics.SettingsMaxHeight);
            var layout = rows.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = metrics.SettingsRowGap;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlHeight = true;
            layout.childControlWidth = false;
            layout.childForceExpandHeight = false;
            var view = panel.gameObject.AddComponent<SettingsView>();
            view.textSpeed = kit.SettingsSlider("TextSpeed", rows, kit.Caption(nameof(NovelCaptions.textSpeed)));
            view.autoSpeed = kit.SettingsSlider("AutoSpeed", rows, kit.Caption(nameof(NovelCaptions.autoSpeed)));
            view.musicVolume = kit.SettingsSlider("Music", rows, kit.Caption(nameof(NovelCaptions.music)));
            view.sfxVolume = kit.SettingsSlider("Sfx", rows, kit.Caption(nameof(NovelCaptions.sfx)));
            view.voiceVolume = kit.SettingsSlider("Voice", rows, kit.Caption(nameof(NovelCaptions.voice)));
            if (!portrait)
                view.fullScreen = kit.SettingsToggle("FullScreenToggle", rows, kit.Caption(nameof(NovelCaptions.fullScreen)));
            view.skipUnread = kit.SettingsToggle("SkipUnreadToggle", rows, kit.Caption(nameof(NovelCaptions.skipUnread)));
            if (withLanguages)
            {
                view.languageButton = kit.SettingsValueButton("Language", rows, kit.Caption(nameof(NovelCaptions.language)), out GameObject row, out TMP_Text name);
                view.languageRow = row;
                view.languageName = name;
            }
            kit.CloseButton(panel, column, kit.Caption(nameof(NovelCaptions.back)));
            var heights = new LayoutProfile.AreaHeight
            {
                element = rows.parent.parent.GetComponent<LayoutElement>(),
                normal = normal,
                compact = Mathf.Min(RowsHeight(portrait ? kit.ButtonHeight : kit.Theme.compact.button), metrics.SettingsMaxHeight),
            };
            return (panel, view, heights);
        }

        public static (NovelPanel Panel, EndingsView View) BuildEndings(NovelUiKit kit, Transform root, NovelSetup setup)
        {
            NovelCaptions captions = kit.Theme.captions;
            NovelPanel panel = kit.Panel("Endings", root, kit.Caption(nameof(NovelCaptions.endingsHeading)), true, out RectTransform column);
            int count = setup.endings.Length;
            NovelLayoutMetrics metrics = kit.Metrics;
            RectTransform rows = kit.Scroll("EndingsScroll", "EndingRows", column, metrics.RowWidth, count * metrics.EndingRowHeight + (count - 1) * metrics.EndingRowGap, metrics.ListMaxHeight);
            var layout = rows.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = metrics.EndingRowGap;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            TMP_Text template = kit.BodyText("EndingRow", rows, captions.endingHidden, metrics.EndingSize);
            template.rectTransform.sizeDelta = new Vector2(metrics.RowWidth, metrics.EndingRowHeight);
            template.gameObject.AddComponent<LayoutElement>().preferredHeight = metrics.EndingRowHeight;
            template.gameObject.SetActive(false);
            var view = panel.gameObject.AddComponent<EndingsView>();
            view.endings = setup.endings;
            view.rowTemplate = template;
            view.hiddenText = captions.endingHidden;
            kit.CloseButton(panel, column, kit.Caption(nameof(NovelCaptions.back)));
            return (panel, view);
        }

        public static (NovelPanel Grid, NovelPanel Viewer, GalleryView View) BuildGallery(NovelUiKit kit, Transform root, NovelSetup setup)
        {
            NovelTheme theme = kit.Theme;
            NovelLayoutMetrics metrics = kit.Metrics;
            NovelPanel panel = kit.Panel("Gallery", root, kit.Caption(nameof(NovelCaptions.galleryHeading)), true, out RectTransform column);

            RectTransform content = kit.Scroll("Scroll", "Grid", column, metrics.GalleryColumns * metrics.GalleryCell.x + (metrics.GalleryColumns - 1) * metrics.GalleryGap + metrics.GalleryExtraWidth, metrics.ListMaxHeight, metrics.ListMaxHeight);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = metrics.GalleryCell;
            grid.spacing = new Vector2(metrics.GalleryGap, metrics.GalleryGap);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = metrics.GalleryColumns;

            RectTransform cellRect = kit.Node("GalleryCell", content);
            Image picture = kit.Image(cellRect, Color.white);
            picture.preserveAspect = true;
            var cellButton = cellRect.gameObject.AddComponent<Button>();
            cellButton.targetGraphic = picture;
            RectTransform placeholder = kit.Node("Placeholder", cellRect);
            NovelUiKit.Stretch(placeholder);
            kit.Image(placeholder, theme.button).raycastTarget = false;
            TMP_Text locked = kit.BodyText("Label", placeholder, kit.Caption(nameof(NovelCaptions.galleryLocked)), metrics.GalleryLockedSize);
            NovelUiKit.Stretch(locked.rectTransform);
            var cell = cellRect.gameObject.AddComponent<GalleryCellView>();
            cell.button = cellButton;
            cell.image = picture;
            cell.placeholder = placeholder.gameObject;
            cellRect.gameObject.SetActive(false);

            // Full screen: a click anywhere closes it.
            RectTransform viewerRoot = kit.Node("GalleryViewer", root);
            NovelUiKit.Stretch(viewerRoot);
            Image background = kit.Image(viewerRoot, new Color(theme.ink.r, theme.ink.g, theme.ink.b, 1f));
            var viewerButton = viewerRoot.gameObject.AddComponent<Button>();
            viewerButton.targetGraphic = background;
            viewerButton.transition = Selectable.Transition.None;
            RectTransform pictureRect = kit.Node("Picture", viewerRoot);
            NovelUiKit.Stretch(pictureRect);
            Image viewerImage = kit.Image(pictureRect, Color.white);
            viewerImage.preserveAspect = true;
            viewerImage.raycastTarget = false;
            var viewer = viewerRoot.gameObject.AddComponent<NovelPanel>();
            viewer.closeButton = viewerButton;
            RectTransform arrows = kit.Node("Arrows", viewerRoot);
            NovelUiKit.Stretch(arrows);
            arrows.gameObject.AddComponent<SafeAreaFitter>();
            Button previous = ViewerArrow(kit, arrows, "PreviousButton", "<", new Vector2(0f, 0.5f), metrics.ArrowMargin);
            Button next = ViewerArrow(kit, arrows, "NextButton", ">", new Vector2(1f, 0.5f), -metrics.ArrowMargin);
            viewerRoot.gameObject.SetActive(false);

            var view = panel.gameObject.AddComponent<GalleryView>();
            view.library = setup.backgrounds;
            view.content = content;
            view.cellTemplate = cell;
            view.viewerPanel = viewer;
            view.viewerImage = viewerImage;
            view.previousButton = previous;
            view.nextButton = next;
            viewerRoot.gameObject.AddComponent<GalleryViewerControls>().gallery = view;
            kit.CloseButton(panel, column, kit.Caption(nameof(NovelCaptions.back)));
            return (panel, viewer, view);
        }

        // See-through, as it lies over the picture.
        private static Button ViewerArrow(NovelUiKit kit, Transform parent, string name, string label, Vector2 side, float offset)
        {
            Button arrow = kit.Button(name, parent, label);
            var rect = (RectTransform)arrow.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = side;
            rect.anchoredPosition = new Vector2(offset, 0f);
            // LayoutProfile sets the height, as on every button.
            rect.sizeDelta = new Vector2(kit.Metrics.ArrowWidth, kit.ButtonHeight);
            Color colour = arrow.targetGraphic.color;
            arrow.targetGraphic.color = new Color(colour.r, colour.g, colour.b, colour.a * 0.6f);
            arrow.GetComponentInChildren<TMP_Text>().richText = false;
            // Left and Right turn the picture; they must not move the selection too.
            arrow.navigation = new Navigation { mode = Navigation.Mode.None };
            return arrow;
        }
    }
}
