using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class ReadingKeyboardInputTests
    {
        private readonly List<GameObject> _spawned = new();
        private bool _ctrl, _escape;
        private float _wheel;
        private ReadingState _state;
        private HistoryView _history;

        // NUnit keeps one fixture instance for the whole class, so the fake keys are reset per test.
        [SetUp]
        public void SetUp()
        {
            _ctrl = false;
            _escape = false;
            _wheel = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                Object.DestroyImmediate(go);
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

        private ReadingKeyboardInput CreateInput(bool tallList = false)
        {
            _history = Node("History").AddComponent<HistoryView>();
            _history.panel = Node("Panel", _history.transform);
            var panelRect = (RectTransform)_history.panel.transform;
            panelRect.sizeDelta = new Vector2(100, 100);
            _history.scroll = _history.panel.AddComponent<ScrollRect>();
            _history.scroll.movementType = ScrollRect.MovementType.Clamped;
            _history.content = (RectTransform)Node("Content", _history.panel.transform).transform;
            _history.content.anchorMin = _history.content.anchorMax = _history.content.pivot = new Vector2(0.5f, 1f);
            _history.content.sizeDelta = new Vector2(100, tallList ? 1000 : 10);
            _history.scroll.content = _history.content;
            _history.entryTemplate = Node("Entry", _history.content).AddComponent<HistoryEntryView>();
            _history.panel.SetActive(false);

            var input = Node("Keyboard").AddComponent<ReadingKeyboardInput>();
            input.history = _history;
            input.CtrlHeld = () => _ctrl;
            input.EscapeDown = () => _escape;
            input.Wheel = () => _wheel;
            _state = new ReadingState("s", null);
            _history.Bind(_state);
            input.Bind(_state);
            return input;
        }

        [Test]
        public void CtrlHeld_SkipsWhileHeld()
        {
            var input = CreateInput();

            _ctrl = true;
            input.Tick();
            Assert.That(_state.Mode, Is.EqualTo(ReadingMode.Skip));

            _ctrl = false;
            input.Tick();
            Assert.That(_state.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void CtrlReleaseAfterSkipStoppedItself_LeavesMode()
        {
            var input = CreateInput();
            _ctrl = true;
            input.Tick();
            _state.Mode = ReadingMode.Normal; // an unread line stopped skip
            input.Tick();
            _state.Mode = ReadingMode.Auto; // the player turned auto on

            _ctrl = false;
            input.Tick();

            Assert.That(_state.Mode, Is.EqualTo(ReadingMode.Auto));
        }

        [Test]
        public void CtrlDuringAuto_ReleaseReturnsToNormal()
        {
            var input = CreateInput();
            _state.Mode = ReadingMode.Auto;

            _ctrl = true;
            input.Tick();
            Assert.That(_state.Mode, Is.EqualTo(ReadingMode.Skip));

            _ctrl = false;
            input.Tick();
            Assert.That(_state.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void CtrlWhileHistoryOpen_DoesNothing()
        {
            var input = CreateInput();
            _history.Open();

            _ctrl = true;
            input.Tick();

            Assert.That(_state.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void WheelUp_OpensHistory()
        {
            var input = CreateInput();

            _wheel = 1f;
            input.Tick();

            Assert.That(_history.IsOpen, Is.True);
        }

        [Test]
        public void Escape_ClosesHistory()
        {
            var input = CreateInput();
            _history.Open();

            _escape = true;
            input.Tick();

            Assert.That(_history.IsOpen, Is.False);
        }

        [Test]
        public void Escape_LeftToTheGame_WhenTurnedOff()
        {
            var input = CreateInput();
            input.escapeClosesHistory = false;
            _history.Open();

            _escape = true;
            input.Tick();

            Assert.That(_history.IsOpen, Is.True);
        }

        [Test]
        public void WheelDownAtBottom_ClosesHistory()
        {
            var input = CreateInput();
            _wheel = 1f;
            input.Tick();

            _wheel = -1f;
            input.Tick();

            Assert.That(_history.IsOpen, Is.False);
        }

        [Test]
        public void WheelDownNotAtBottom_KeepsOpen()
        {
            var input = CreateInput(tallList: true);
            _history.Open();
            _history.scroll.verticalNormalizedPosition = 1f;
            Assert.That(_history.AtBottom, Is.False, "test setup: list scrolled to the top");

            _wheel = -1f;
            input.Tick();

            Assert.That(_history.IsOpen, Is.True);
        }
    }
}
