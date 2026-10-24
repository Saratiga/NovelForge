using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NovelForge.PlayMode.Tests
{
    // Reading through real frames: a script read once is replayed in skip and stops at its choice; history comes
    // back after a load; the history panel opens scrolled to its end once layout has run.
    public class ReadingPlayModeTests
    {
        private const string Story =
            "label start\n" +
            "> One\n" +
            "> Two\n" +
            "> Three\n" +
            "choice\n" +
            "\"Left\" -> a\n" +
            "\"Right\" -> b\n" +
            "label a\n" +
            "> After left\n" +
            "jump done\n" +
            "label b\n" +
            "> After right\n" +
            "label done\n";

        private class ManualAdvance : IAdvanceInputSource
        {
            public bool Pending;

            public bool ConsumeAdvanceRequest()
            {
                if (!Pending)
                    return false;
                Pending = false;
                return true;
            }
        }

        private readonly List<Object> _spawned = new();
        private string _directory;
        private NovelRunner _runner;
        private ManualAdvance _advance;
        private DialogueBoxView _box;
        private ChoiceView _choices;
        private HistoryView _history;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeReadingPlayMode_" + Guid.NewGuid());

            var canvasObject = Track(new GameObject("Canvas", typeof(RectTransform)));
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.AddComponent<CanvasScaler>();

            _box = canvasObject.AddComponent<DialogueBoxView>();
            _box.nameText = Child<TextMeshProUGUI>(canvasObject.transform, "Name");
            _box.bodyText = Child<TextMeshProUGUI>(canvasObject.transform, "Body");
            _box.secondsPerCharacter = 0f;
            _advance = new ManualAdvance();
            _box.AdvanceInput = _advance;

            var dialogue = canvasObject.AddComponent<DialoguePresenter>();
            dialogue.dialogueBox = _box;

            _choices = canvasObject.AddComponent<ChoiceView>();
            _choices.optionButtons = new[] { OptionButton(canvasObject.transform, "Option0"), OptionButton(canvasObject.transform, "Option1") };

            _history = BuildHistory(canvasObject.transform);

            _runner = canvasObject.AddComponent<NovelRunner>();
            _runner.dialogue = dialogue;
            _runner.choices = _choices;
            _runner.history = _history;
            _runner.ReadLogStorage = new JsonReadLogStorage(_directory);
            var asset = Track(ScriptableObject.CreateInstance<NovelScriptAsset>());
            asset.name = "reading";
            asset.Source = Story;
            _runner.script = asset;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in _spawned)
            {
                if (obj != null)
                    Object.Destroy(obj);
            }
            _spawned.Clear();
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        private T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private static T Child<T>(Transform parent, string name) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<T>() ?? go.AddComponent<T>();
        }

        private static Button OptionButton(Transform parent, string name)
        {
            var button = Child<Button>(parent, name);
            Child<TextMeshProUGUI>(button.transform, "Label");
            button.gameObject.SetActive(false);
            return button;
        }

        // Laid out like a real panel: a 400×300 viewport, rows in a vertical layout that sizes the content.
        private static HistoryView BuildHistory(Transform parent)
        {
            var view = Child<HistoryView>(parent, "History");
            var panel = Child<RectTransform>(view.transform, "Panel");
            panel.sizeDelta = new Vector2(400, 300);
            view.panel = panel.gameObject;
            view.scroll = panel.gameObject.AddComponent<ScrollRect>();
            view.scroll.horizontal = false;
            view.scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = Child<RectMask2D>(panel, "Viewport").rectTransform;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.sizeDelta = Vector2.zero;
            view.scroll.viewport = viewport;
            var content = Child<VerticalLayoutGroup>(viewport, "Content");
            content.childControlHeight = true;
            content.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            view.content = (RectTransform)content.transform;
            view.content.anchorMin = new Vector2(0f, 1f);
            view.content.anchorMax = new Vector2(1f, 1f);
            view.content.pivot = new Vector2(0.5f, 1f);
            view.scroll.content = view.content;

            var row = Child<HistoryEntryView>(view.content, "Entry");
            row.gameObject.AddComponent<VerticalLayoutGroup>().childControlHeight = true;
            // Text without a font asset measures zero; a fixed row height keeps the layout real.
            var rowSize = row.gameObject.AddComponent<LayoutElement>();
            rowSize.minHeight = rowSize.preferredHeight = 30f;
            row.nameText = Child<TextMeshProUGUI>(row.transform, "Name");
            row.bodyText = Child<TextMeshProUGUI>(row.transform, "Body");
            row.gameObject.SetActive(false);
            view.entryTemplate = row;
            view.panel.SetActive(false);
            return view;
        }

        // Only waits; the caller asserts afterwards (an assertion inside a nested enumerator can hang the runner).
        private static IEnumerator WaitUntilOrTimeout(Func<bool> condition, float timeoutSeconds = 5f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        private bool ChoiceShown => _choices.optionButtons[0].gameObject.activeSelf;

        private IEnumerator ClickThrough(string text)
        {
            yield return WaitUntilOrTimeout(() => _box.bodyText.text == text);
            _advance.Pending = true;
            yield return null;
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator ReplayInSkip_StopsAtChoice_HistorySurvivesLoad()
        {
            bool finished = false;
            _runner.OnFinished += () => finished = true;

            _runner.Play();
            foreach (string line in new[] { "One", "Two", "Three" })
                yield return ClickThrough(line);
            yield return WaitUntilOrTimeout(() => ChoiceShown);
            _choices.optionButtons[0].onClick.Invoke();
            yield return ClickThrough("After left");
            yield return WaitUntilOrTimeout(() => finished);
            Assert.IsTrue(finished, "first playthrough finished");

            _runner.Play();
            _runner.Reading.Mode = ReadingMode.Skip;
            yield return WaitUntilOrTimeout(() => ChoiceShown, 2f);
            Assert.IsTrue(ChoiceShown, "skip reached the choice without clicks");
            Assert.AreEqual(ReadingMode.Normal, _runner.Reading.Mode, "skip stopped at the choice");
            CollectionAssert.AreEqual(new[] { "One", "Two", "Three" }, _runner.Reading.History.Select(e => e.Text).ToArray());

            var storage = new JsonSaveStorage(_directory);
            new SaveLoadController(_runner.Playback, _runner.Context, "reading", storage).SaveTo("slot");
            _runner.Prepare();
            SaveLoadResult result = new SaveLoadController(_runner.Playback, _runner.Context, "reading", storage).LoadInto("slot");
            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            Assert.AreEqual(3, _runner.Reading.History.Count, "history after load");

            _history.Open();
            yield return null;
            Assert.AreEqual(3, _history.content.GetComponentsInChildren<HistoryEntryView>().Length, "rows after load");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator LongHistory_OpensAtItsEnd()
        {
            _runner.Prepare();
            _runner.Reading.RestoreHistory(Enumerable.Range(1, 60)
                .Select(i => new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "Line " + i }));

            _history.Open();
            yield return null;
            yield return null;

            Assert.Greater(_history.content.rect.height, 300f, "test setup: the list is taller than the viewport");
            Assert.IsTrue(_history.AtBottom, $"opened at its end, position {_history.scroll.verticalNormalizedPosition}");
        }
    }
}
