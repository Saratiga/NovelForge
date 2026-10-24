using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using NovelForge.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class HistoryViewTests
    {
        private readonly List<Object> _spawned = new();
        private ReadingState _reading;

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in _spawned)
                Object.DestroyImmediate(obj);
            _spawned.Clear();
        }

        private GameObject Node(string name, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null)
                go.transform.SetParent(parent, false);
            else
                _spawned.Add(go);
            return go;
        }

        private HistoryView CreateView()
        {
            var root = Node("History");
            var view = root.AddComponent<HistoryView>();
            view.panel = Node("Panel", root.transform);
            view.scroll = view.panel.AddComponent<ScrollRect>();
            view.content = (RectTransform)Node("Content", view.panel.transform).transform;
            view.scroll.content = view.content;

            var template = Node("Entry", view.content);
            var entry = template.AddComponent<HistoryEntryView>();
            entry.nameText = Node("Name", template.transform).AddComponent<TextMeshProUGUI>();
            entry.bodyText = Node("Body", template.transform).AddComponent<TextMeshProUGUI>();
            entry.choiceColor = Color.gray;
            template.SetActive(false);
            view.entryTemplate = entry;

            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "alice";
            alice.displayName = "Alice";
            alice.nameColor = Color.red;
            var library = ScriptableObject.CreateInstance<CharacterLibrary>();
            library.characters = new[] { alice };
            _spawned.Add(alice);
            _spawned.Add(library);
            view.library = library;

            view.closeButton = Node("Close", root.transform).AddComponent<Button>();
            view.panel.SetActive(false);

            _reading = new ReadingState("story", null);
            view.Bind(_reading);
            return view;
        }

        private static List<HistoryEntryView> Rows(HistoryView view) =>
            view.content.GetComponentsInChildren<HistoryEntryView>(includeInactive: false).ToList();

        [Test]
        public void Open_BuildsOneRowPerEntry()
        {
            var view = CreateView();
            _reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, CharacterId = "alice", Text = "Hi" });
            _reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, CharacterId = null, Text = "Rain." });
            _reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Choice, Text = "Yes" });

            view.Open();

            Assert.That(view.IsOpen, Is.True);
            var rows = Rows(view);
            Assert.That(rows.Count, Is.EqualTo(3));

            Assert.That(rows[0].nameText.gameObject.activeSelf, Is.True);
            Assert.That(rows[0].nameText.text, Is.EqualTo("Alice"));
            Assert.That(rows[0].nameText.color, Is.EqualTo(Color.red));
            Assert.That(rows[0].bodyText.text, Is.EqualTo("Hi"));

            Assert.That(rows[1].nameText.gameObject.activeSelf, Is.False);
            Assert.That(rows[1].bodyText.text, Is.EqualTo("Rain."));

            Assert.That(rows[2].nameText.gameObject.activeSelf, Is.False);
            Assert.That(rows[2].bodyText.text, Is.EqualTo("→ Yes"));
            Assert.That(rows[2].bodyText.color, Is.EqualTo(Color.gray));
        }

        [Test]
        public void LineRow_KeepsTemplateBodyColour_EvenWhenBoundBeforeTemplate()
        {
            var view = CreateView();
            HistoryEntryView template = view.entryTemplate;
            template.bodyText.color = Color.yellow;
            view.entryTemplate = null;
            var fresh = new ReadingState("story", null);
            view.Bind(fresh);
            view.entryTemplate = template;
            fresh.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Choice, Text = "Yes" });
            fresh.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "Rain." });

            view.Open();

            Assert.That(Rows(view)[1].bodyText.color, Is.EqualTo(Color.yellow));
        }

        [Test]
        public void UnknownSpeaker_ShowsRawId()
        {
            var view = CreateView();
            _reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, CharacterId = "ghost", Text = "Boo" });

            view.Open();

            Assert.That(Rows(view)[0].nameText.text, Is.EqualTo("ghost"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Open_StopsAutoAndSkip()
        {
            var view = CreateView();
            _reading.Mode = ReadingMode.Auto;

            view.Open();

            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void Reopen_DoesNotDuplicateRows()
        {
            var view = CreateView();
            _reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "one" });
            view.Open();
            view.Close();
            _reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "two" });

            view.Open();

            Assert.That(Rows(view).Select(r => r.bodyText.text), Is.EqualTo(new[] { "one", "two" }));
        }

        [Test]
        public void MissingTemplate_LogsAndStaysClosed()
        {
            var view = CreateView();
            view.entryTemplate = null;

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: HistoryView"));
            view.Open();

            Assert.That(view.IsOpen, Is.False);
        }

        // A panel under an inactive screen (a title screen hiding the gameplay UI) must not open unseen and then
        // cover the next run.
        [Test]
        public void Open_UnderAnInactiveParent_DoesNothing()
        {
            var view = CreateView();
            var screen = Node("Screen");
            view.transform.SetParent(screen.transform, false);
            screen.SetActive(false);

            view.Open();

            Assert.That(view.IsOpen, Is.False);
        }

        [Test]
        public void CloseButton_Closes()
        {
            var view = CreateView();
            view.Open();

            view.closeButton.onClick.Invoke();

            Assert.That(view.IsOpen, Is.False);
        }
    }
}
