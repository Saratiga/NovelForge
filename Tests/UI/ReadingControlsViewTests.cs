using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class ReadingControlsViewTests
    {
        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        private T Make<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go.AddComponent<T>();
        }

        private ReadingControlsView CreateView()
        {
            var view = Make<ReadingControlsView>("Controls");
            view.autoToggle = Make<Toggle>("Auto");
            view.skipToggle = Make<Toggle>("Skip");
            view.autoToggle.isOn = false;
            view.skipToggle.isOn = false;
            return view;
        }

        [Test]
        public void AutoToggle_SetsMode()
        {
            var view = CreateView();
            var state = new ReadingState("s", null);
            view.Bind(state);

            view.autoToggle.isOn = true;
            Assert.That(state.Mode, Is.EqualTo(ReadingMode.Auto));

            view.autoToggle.isOn = false;
            Assert.That(state.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void SkipToggle_SetsMode()
        {
            var view = CreateView();
            var state = new ReadingState("s", null);
            view.Bind(state);

            view.skipToggle.isOn = true;
            Assert.That(state.Mode, Is.EqualTo(ReadingMode.Skip));

            view.skipToggle.isOn = false;
            Assert.That(state.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void ModeChange_UpdatesTogglesWithoutFeedback()
        {
            var view = CreateView();
            var state = new ReadingState("s", null);
            view.Bind(state);
            int changes = 0;
            state.ModeChanged += _ => changes++;

            state.Mode = ReadingMode.Skip;
            Assert.That(view.skipToggle.isOn, Is.True);
            Assert.That(view.autoToggle.isOn, Is.False);

            state.Mode = ReadingMode.Normal;
            Assert.That(view.skipToggle.isOn, Is.False);
            Assert.That(view.autoToggle.isOn, Is.False);
            Assert.That(changes, Is.EqualTo(2));
        }

        [Test]
        public void SwitchingFromAutoToSkip_TurnsAutoOff()
        {
            var view = CreateView();
            var state = new ReadingState("s", null);
            view.Bind(state);

            view.autoToggle.isOn = true;
            view.skipToggle.isOn = true;

            Assert.That(state.Mode, Is.EqualTo(ReadingMode.Skip));
            Assert.That(view.autoToggle.isOn, Is.False);
        }

        [Test]
        public void HistoryButton_OpensHistory()
        {
            var view = CreateView();
            view.historyButton = Make<Button>("HistoryButton");
            var history = Make<HistoryView>("History");
            history.panel = new GameObject("Panel", typeof(RectTransform));
            _spawned.Add(history.panel);
            history.content = (RectTransform)history.panel.transform;
            var template = new GameObject("Entry", typeof(RectTransform)).AddComponent<HistoryEntryView>();
            template.transform.SetParent(history.content, false);
            history.entryTemplate = template;
            history.panel.SetActive(false);
            view.history = history;
            var state = new ReadingState("s", null);
            history.Bind(state);
            view.Bind(state);

            view.historyButton.onClick.Invoke();

            Assert.That(history.IsOpen, Is.True);
        }

        [Test]
        public void RollbackButton_InvokesTheDelegate()
        {
            var view = CreateView();
            view.rollbackButton = Make<Button>("RollbackButton");
            int called = 0;
            view.BindRollback(() =>
            {
                called++;
                return true;
            });

            view.rollbackButton.onClick.Invoke();

            Assert.That(called, Is.EqualTo(1));
        }

        [Test]
        public void MissingControls_AreSkipped()
        {
            var view = Make<ReadingControlsView>("Controls");
            var state = new ReadingState("s", null);

            Assert.DoesNotThrow(() =>
            {
                view.Bind(state);
                state.Mode = ReadingMode.Auto;
                state.Mode = ReadingMode.Normal;
            });
        }

        [Test]
        public void Rebind_DropsOldState()
        {
            var view = CreateView();
            var first = new ReadingState("a", null);
            var second = new ReadingState("b", null);
            view.Bind(first);
            view.Bind(second);

            first.Mode = ReadingMode.Skip;

            Assert.That(view.skipToggle.isOn, Is.False);
            view.autoToggle.isOn = true;
            Assert.That(first.Mode, Is.EqualTo(ReadingMode.Skip));
            Assert.That(second.Mode, Is.EqualTo(ReadingMode.Auto));
        }
    }
}
