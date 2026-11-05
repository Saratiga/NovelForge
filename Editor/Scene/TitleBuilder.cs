using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.Editor
{
    internal static class TitleBuilder
    {
        private const float CornerGap = 20f, CornerWidth = 280f, CornerMargin = 32f;

        public class Result
        {
            public RectTransform Root;
            public RectTransform Column;
            public Button NewGame, Continue, Load, Exit, Endings, Gallery, Settings;
        }

        public static Result Build(NovelUiKit kit, Transform canvas, NovelSetup setup, bool withEndings)
        {
            NovelTheme theme = kit.Theme;
            NovelCaptions captions = theme.captions;
            RectTransform root = kit.Node("Title", canvas);
            NovelUiKit.Stretch(root);
            Image background = kit.Image(root, theme.titleBackground != null ? Color.white : theme.ink);
            background.sprite = theme.titleBackground;
            // The background fills the screen; what the player reads and taps stays clear of a notch.
            RectTransform content = kit.Node("Content", root);
            NovelUiKit.Stretch(content);
            content.gameObject.AddComponent<NovelForge.UI.SafeAreaFitter>();
            TMP_Text title = kit.Text("TitleText", content, new CaptionText(setup.title, "title"), theme.titleSize, true, theme.paper, TextAlignmentOptions.Center);
            NovelUiKit.Anchor(title.rectTransform, new Vector2(0.5f, 0.72f), new Vector2(1400f, 180f));
            TMP_Text subtitle = kit.Text("Subtitle", content, new CaptionText(setup.subtitle, "subtitle"), theme.subtitleSize, false, theme.accent, TextAlignmentOptions.Center);
            NovelUiKit.Anchor(subtitle.rectTransform, new Vector2(0.5f, 0.6f), new Vector2(1000f, 60f));
            RectTransform column = kit.Column("Buttons", content, new Vector2(0.5f, 0.32f));

            var result = new Result
            {
                Root = root,
                Column = column,
                NewGame = kit.Button("NewGameButton", column, kit.Caption(nameof(NovelCaptions.newGame))),
                Continue = kit.Button("ContinueButton", column, kit.Caption(nameof(NovelCaptions.continueGame))),
                Load = kit.Button("LoadGameButton", column, kit.Caption(nameof(NovelCaptions.loadGame))),
                Exit = kit.Button("ExitButton", column, kit.Caption(nameof(NovelCaptions.exit))),
            };

            // Endings, gallery and settings sit in the bottom corners, so the column stays short enough for a phone.
            float left = CornerMargin;
            if (withEndings)
            {
                result.Endings = kit.CornerButton("EndingsButton", content, kit.Caption(nameof(NovelCaptions.endings)), Vector2.zero, new Vector2(left, CornerMargin));
                left += CornerWidth + CornerGap;
            }
            result.Gallery = kit.CornerButton("GalleryButton", content, kit.Caption(nameof(NovelCaptions.gallery)), Vector2.zero, new Vector2(left, CornerMargin));
            result.Settings = kit.CornerButton("SettingsButton", content, kit.Caption(nameof(NovelCaptions.settings)), new Vector2(1f, 0f), new Vector2(-CornerMargin, CornerMargin));
            return result;
        }
    }
}
