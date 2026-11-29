using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class ReadingKeyboardInputTests
    {
        private const string RollbackStory =
            "label start\n" +
            "> one\n" +
            "set x = 1\n" +
            "> two\n" +
            "> three\n" +
            "end good\n";

        private readonly List<GameObject> _spawned = new();
        private bool _ctrl, _escape, _back;
        private float _wheel;
        private ReadingState _state;
        private HistoryView _history;

        // NUnit keeps one fixture instance for the whole class, so the fake keys are reset per test.
        [SetUp]
        public void SetUp()
        {
            _ctrl = false;
            _escape = false;
            _back = false;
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
            input.BackDown = () => _back;
            _state = new ReadingState("s", null);
            _history.Bind(_state);
            input.Bind(_state);
            return input;
        }

        // A real runner driven by hand to the first line: EditMode's coroutine engine stops at the
        // first frame wait, leaving the run live on "one" with its capture in the buffer.
        private NovelRunner CreateRunner()
        {
            var go = new GameObject("NovelRunner");
            _spawned.Add(go);
            var runner = go.AddComponent<NovelRunner>();
            runner.dialogue = go.AddComponent<DialoguePresenter>();
            var box = go.AddComponent<DialogueBoxView>();
            box.nameText = Node("Name", go.transform).AddComponent<TextMeshProUGUI>();
            box.bodyText = Node("Body", go.transform).AddComponent<TextMeshProUGUI>();
            box.AdvanceInput = new FakeAdvanceInputSource();
            runner.dialogue.dialogueBox = box;
            runner.ReadLogStorage = new MemoryReadLogStorage();
            runner.SettingsStorage = new MemorySettingsStorage();
            runner.ProgressStorage = new MemoryProgressStorage();
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = RollbackStory;
            runner.script = asset;
            runner.Prepare();
            StepToTheFirstSuspension(runner.RunAndNotify());
            return runner;
        }

        // Follows the yielded chain down to the first real frame wait, resuming a parent whose nested
        // routine finishes — what Unity's coroutine engine does within one frame.
        private static void StepToTheFirstSuspension(IEnumerator chain)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(chain);
            while (stack.Count > 0)
            {
                IEnumerator current = stack.Peek();
                if (!current.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                if (current.Current is IEnumerator nested)
                {
                    stack.Push(nested);
                    continue;
                }
                // A real wait (the line on screen): the frame ends with the chain suspended here.
                return;
            }
        }

        // Moves the run to another command and captures it, standing in for the steps EditMode
        // coroutines do not take.
        private static void RestAt(NovelRunner runner, int pointerIndex)
        {
            runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = pointerIndex, CallStack = new int[0] });
            runner.Context.OnRestPoint?.Invoke();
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

        [Test]
        public void BackKey_RollsTheStoryBack()
        {
            NovelRunner runner = CreateRunner();
            int firstLine = runner.Playback.CurrentIndex;
            RestAt(runner, firstLine + 3);
            Assert.That(runner.CanRollback, Is.True, "test setup: a record to go back to");
            var input = CreateInput();
            input.runner = runner;

            _back = true;
            input.Tick();

            Assert.That(runner.Playback.CurrentIndex, Is.EqualTo(firstLine), "the previous line shows again");
        }

        [Test]
        public void BackKey_WithHistoryOpen_DoesNotRollBack()
        {
            NovelRunner runner = CreateRunner();
            int secondLine = runner.Playback.CurrentIndex + 3;
            RestAt(runner, secondLine);
            var input = CreateInput();
            input.runner = runner;
            _history.Open();

            _back = true;
            input.Tick();

            Assert.That(runner.Playback.CurrentIndex, Is.EqualTo(secondLine), "an open history owns the keys");
        }

        [Test]
        public void BackKey_WithoutARunner_DoesNotThrow()
        {
            var input = CreateInput();

            _back = true;

            Assert.DoesNotThrow(() => input.Tick());
        }
    }
}
