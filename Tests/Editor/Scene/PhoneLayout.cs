using System.Collections.Generic;
using System.Linq;
using NovelForge.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.Editor.Tests
{
    // Lays a built scene out at a phone's size in edit mode: an overlay canvas takes its size from the Game view, so the
    // canvas goes to world space at the size the scaler would give it. Sizes are logical pixels, as StatCounter lists them.
    internal static class PhoneLayout
    {
        public const float CanvasWidth = 1080f;
        public const float SafeTop = 0.06f, SafeBottom = 0.03f;

        // The spec's six most common phones, then the shortest and the tallest that must still work.
        public static readonly (int Width, int Height)[] Sizes =
        {
            (414, 896), (360, 800), (390, 844), (393, 873), (384, 832), (360, 780), (360, 640), (360, 840),
        };

        public static IEnumerable<object[]> Cases()
        {
            foreach ((int width, int height) in Sizes)
            {
                yield return new object[] { width, height, false };
                yield return new object[] { width, height, true };
            }
        }

        public static void Show(BuiltScene built, int width, int height, bool safeArea)
        {
            Canvas canvas = built.Canvas;
            canvas.renderMode = RenderMode.WorldSpace;
            Object.DestroyImmediate(canvas.GetComponent<CanvasScaler>());
            var root = (RectTransform)canvas.transform;
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = Vector2.zero;
            root.localScale = Vector3.one;
            root.sizeDelta = new Vector2(CanvasWidth, CanvasWidth * height / width);

            Rect safe = safeArea
                ? new Rect(0f, height * SafeBottom, width, height * (1f - SafeTop - SafeBottom))
                : new Rect(0f, 0f, width, height);
            foreach (SafeAreaFitter fitter in canvas.GetComponentsInChildren<SafeAreaFitter>(true))
            {
                var (min, max) = SafeAreaFitter.ToAnchors(safe, width, height);
                var rect = (RectTransform)fitter.transform;
                rect.anchorMin = min;
                rect.anchorMax = max;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            canvas.GetComponent<LayoutProfile>().Apply();
            foreach (ScreenFill fill in canvas.GetComponentsInChildren<ScreenFill>(true))
                fill.FitNow();
            Rebuild(built);
        }

        // Title only.
        public static void ShowTitle(BuiltScene built)
        {
            HideEverything(built);
            built.Flow.titleScreen.SetActive(true);
            Rebuild(built);
        }

        // The story, with four options up and history closed.
        public static void ShowStory(BuiltScene built, bool withOptions)
        {
            HideEverything(built);
            built.Flow.gameplayUi.SetActive(true);
            ChoiceView choices = built.Dialogue.Choices;
            choices.blocker.SetActive(withOptions);
            foreach (Button option in choices.optionButtons)
                option.gameObject.SetActive(withOptions);
            Rebuild(built);
        }

        public static void ShowPanel(BuiltScene built, NovelPanel panel)
        {
            HideEverything(built);
            panel.gameObject.SetActive(true);
            Rebuild(built);
        }

        public static void ShowHistory(BuiltScene built)
        {
            ShowStory(built, false);
            built.Dialogue.History.panel.SetActive(true);
            Rebuild(built);
        }

        private static void HideEverything(BuiltScene built)
        {
            built.Flow.titleScreen.SetActive(false);
            built.Flow.gameplayUi.SetActive(false);
            foreach (NovelPanel panel in built.Flow.panels)
                panel.gameObject.SetActive(false);
            built.Dialogue.History.panel.SetActive(false);
        }

        private static void Rebuild(BuiltScene built)
        {
            var root = (RectTransform)built.Canvas.transform;
            foreach (ContentSizeFitter fitter in root.GetComponentsInChildren<ContentSizeFitter>(false))
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)fitter.transform);
            foreach (LayoutGroup group in root.GetComponentsInChildren<LayoutGroup>(false))
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)group.transform);
            foreach (ContentSizeFitter fitter in root.GetComponentsInChildren<ContentSizeFitter>(false))
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)fitter.transform);
        }

        public static Rect WorldRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        // The rectangle a player can reach at this size.
        public static Rect SafeRect(BuiltScene built, int width, int height, bool safeArea)
        {
            Rect canvas = WorldRect((RectTransform)built.Canvas.transform);
            if (!safeArea)
                return canvas;
            return Rect.MinMaxRect(canvas.xMin, canvas.yMin + canvas.height * SafeBottom, canvas.xMax, canvas.yMax - canvas.height * SafeTop);
        }

        // Active buttons, toggles, sliders and texts outside the rectangle, by name. Anything inside a scroll area's
        // viewport is judged by that viewport, as the list scrolls.
        public static List<string> Outside(BuiltScene built, Rect area)
        {
            var outside = new List<string>();
            var root = (RectTransform)built.Canvas.transform;
            IEnumerable<RectTransform> targets = root.GetComponentsInChildren<Selectable>(false).Select(s => (RectTransform)s.transform)
                .Concat(root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.rectTransform));
            foreach (RectTransform target in targets)
            {
                ScrollRect scroll = target.GetComponentInParent<ScrollRect>();
                bool inList = scroll != null && scroll.viewport != null && target.IsChildOf(scroll.viewport);
                if (target.GetComponent<GalleryViewerControls>() != null || inList)
                    continue;
                Rect rect = WorldRect(target);
                const float slack = 0.5f;
                if (rect.xMin < area.xMin - slack || rect.xMax > area.xMax + slack || rect.yMin < area.yMin - slack || rect.yMax > area.yMax + slack)
                    outside.Add($"{target.parent.name}/{target.name} {rect} not in {area}");
            }
            return outside;
        }

        // Scroll viewports outside the rectangle, and list items wider than their viewport.
        public static List<string> ListsOutside(BuiltScene built, Rect area)
        {
            var problems = new List<string>();
            foreach (ScrollRect scroll in built.Canvas.GetComponentsInChildren<ScrollRect>(false))
            {
                Rect viewport = WorldRect(scroll.viewport);
                const float slack = 0.5f;
                if (viewport.xMin < area.xMin - slack || viewport.xMax > area.xMax + slack || viewport.yMin < area.yMin - slack || viewport.yMax > area.yMax + slack)
                    problems.Add($"{scroll.name} viewport {viewport} not in {area}");
                foreach (RectTransform item in scroll.content.Cast<Transform>().OfType<RectTransform>().Where(i => i.gameObject.activeSelf))
                {
                    if (item.rect.width > viewport.width + slack)
                        problems.Add($"{item.name} is {item.rect.width} wide in a list {viewport.width} wide");
                }
            }
            return problems;
        }

        // Active tap targets smaller than a finger at this phone's size.
        public static List<string> TooSmall(BuiltScene built, int widthDp)
        {
            float unitsPerDp = CanvasWidth / widthDp;
            var small = new List<string>();
            foreach (Selectable selectable in built.Canvas.GetComponentsInChildren<Selectable>(false))
            {
                if (selectable.GetComponent<Slider>() != null)
                    continue;
                Rect rect = WorldRect((RectTransform)selectable.transform);
                float dp = Mathf.Min(rect.width, rect.height) / unitsPerDp;
                if (dp < 48f - 0.01f)
                    small.Add($"{selectable.name} {dp:0.#} dp");
            }
            return small;
        }

        // Pairs of active sibling tap targets that cover each other.
        public static List<string> Overlaps(RectTransform parent)
        {
            var overlaps = new List<string>();
            List<RectTransform> children = parent.Cast<Transform>().OfType<RectTransform>()
                .Where(c => c.gameObject.activeSelf && c.GetComponent<Selectable>() != null)
                .ToList();
            for (int a = 0; a < children.Count; a++)
            {
                for (int b = a + 1; b < children.Count; b++)
                {
                    if (WorldRect(children[a]).Overlaps(WorldRect(children[b])))
                        overlaps.Add(children[a].name + " and " + children[b].name);
                }
            }
            return overlaps;
        }
    }
}
