using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NovelForge.Editor.Tests
{
    // One line per object under the canvas: what decides where it lies and how big it is.
    internal static class LayoutSnapshot
    {
        public static string Of(BuiltScene built)
        {
            var lines = new List<string>();
            CanvasScaler scaler = built.Canvas.GetComponent<CanvasScaler>();
            lines.Add($"scaler|{V(scaler.referenceResolution)}|{N(scaler.matchWidthOrHeight)}");
            LayoutProfile profile = built.Canvas.GetComponent<LayoutProfile>();
            lines.Add($"profile|{Sizes(profile.normal)}|{Sizes(profile.compact)}");
            foreach (LayoutProfile.AreaHeight area in profile.heights)
                lines.Add($"area|{area.element.name}|{N(area.normal)}|{N(area.compact)}");
            // The canvas's own rectangle follows the screen the tests run on.
            foreach (Transform child in built.Canvas.transform)
                Walk(child, string.Empty, lines);
            return string.Join("\n", lines) + "\n";
        }

        private static void Walk(Transform node, string parentPath, List<string> lines)
        {
            string path = parentPath + "/" + node.GetSiblingIndex() + ":" + node.name;
            var rect = (RectTransform)node;
            var line = new StringBuilder(path);
            line.Append('|').Append(V(rect.anchorMin)).Append('|').Append(V(rect.anchorMax)).Append('|').Append(V(rect.pivot));
            line.Append('|').Append(V(rect.anchoredPosition)).Append('|').Append(V(rect.sizeDelta));
            var element = node.GetComponent<LayoutElement>();
            if (element != null)
                line.Append("|h=").Append(N(element.preferredHeight));
            var text = node.GetComponent<TMP_Text>();
            if (text != null)
            {
                line.Append("|font=").Append(N(text.fontSize));
                if (text.enableAutoSizing)
                    line.Append("|auto=").Append(N(text.fontSizeMin)).Append(',').Append(N(text.fontSizeMax));
            }
            var linear = node.GetComponent<HorizontalOrVerticalLayoutGroup>();
            if (linear != null)
                line.Append("|gap=").Append(N(linear.spacing));
            var group = node.GetComponent<GridLayoutGroup>();
            if (group != null)
                line.Append("|grid=").Append(V(group.cellSize)).Append('x').Append(group.constraintCount).Append("|gap=").Append(V(group.spacing));
            lines.Add(line.ToString());
            foreach (Transform child in node)
                Walk(child, path, lines);
        }

        private static string Sizes(LayoutProfile.Sizes sizes) => $"{N(sizes.body)},{N(sizes.name)},{N(sizes.button)}";

        private static string V(Vector2 v) => N(v.x) + "," + N(v.y);

        private static string N(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    // Portrait must not move a landscape novel by one unit: this holds every rectangle of a scene against a recorded file.
    // To record again after a change meant for landscape: run with the environment variable NF_WRITE_LAYOUT set.
    public class LandscapeLayoutTests
    {
        private readonly List<Object> _created = new();

        private static string GoldenPath => Path.Combine(
            UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(NovelSceneBuilder).Assembly).resolvedPath,
            "Tests", "Editor", "Scene", "LandscapeLayout.golden.txt");

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (Object made in _created)
                Object.DestroyImmediate(made);
            _created.Clear();
        }

        private T Make<T>() where T : ScriptableObject
        {
            T made = ScriptableObject.CreateInstance<T>();
            _created.Add(made);
            return made;
        }

        private BuiltScene BuiltLandscape()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var theme = Make<NovelTheme>();
            theme.captions = NovelCaptions.English();
            var setup = Make<NovelSetup>();
            setup.title = "My Title";
            setup.subtitle = "My Subtitle";
            setup.scriptId = "my-story";
            setup.story = Make<NovelScriptAsset>();
            setup.story.Source = "label start\n> One\nend first\n";
            setup.characters = Make<CharacterLibrary>();
            setup.backgrounds = Make<BackgroundLibrary>();
            setup.audio = Make<AudioLibrary>();
            setup.theme = theme;
            setup.endings = new[] { new EndingsView.Ending { id = "first", title = "First" } };
            setup.sourceLanguageCode = "en";
            setup.sourceLanguageName = "English";
            var file = new TextAsset("{}");
            _created.Add(file);
            setup.languages = new[] { new LanguageEntry { code = "ru", name = "Русский", file = file } };
            return NovelSceneBuilder.BuildIntoActiveScene(setup);
        }

        [Test]
        public void Scene_MatchesTheRecordedFile()
        {
            string now = LayoutSnapshot.Of(BuiltLandscape());
            if (Environment.GetEnvironmentVariable("NF_WRITE_LAYOUT") != null)
            {
                File.WriteAllText(GoldenPath, now, new UTF8Encoding(false));
                return;
            }

            string[] recorded = File.ReadAllText(GoldenPath).Replace("\r", "").Split('\n');
            string[] current = now.Split('\n');
            for (int i = 0; i < Math.Min(recorded.Length, current.Length); i++)
                Assert.That(current[i], Is.EqualTo(recorded[i]), $"line {i + 1}");
            Assert.That(current.Length, Is.EqualTo(recorded.Length));
        }

        [Test]
        public void Landscape_HoldsTodaysNumbers()
        {
            NovelLayoutMetrics metrics = NovelLayoutMetrics.Landscape();

            Assert.That(metrics.BoxHeight, Is.EqualTo(300f));
            Assert.That(metrics.SlotColumns, Is.EqualTo(3));
            Assert.That(metrics.ListMaxHeight, Is.EqualTo(640f));
            Assert.That(metrics.SettingsMaxHeight, Is.EqualTo(720f));
            Assert.That(metrics.ColumnWidth, Is.EqualTo(560f));
        }
    }
}
