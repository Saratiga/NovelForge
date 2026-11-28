using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using TMPro;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class DialogueBoxReadingTests
    {
        private readonly List<GameObject> _spawned = new();
        private FakeDeltaTimeSource _time;
        private FakeAdvanceInputSource _input;
        private ReadingState _reading;

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        private DialogueBoxView CreateView(float deltaTime)
        {
            GameObject Tracked(string name)
            {
                var go = new GameObject(name);
                _spawned.Add(go);
                return go;
            }

            var view = Tracked("DialogueBoxView").AddComponent<DialogueBoxView>();
            view.nameText = Tracked("Name").AddComponent<TextMeshProUGUI>();
            view.bodyText = Tracked("Body").AddComponent<TextMeshProUGUI>();
            view.secondsPerCharacter = 0.1f;
            _time = new FakeDeltaTimeSource { DeltaTime = deltaTime };
            _input = new FakeAdvanceInputSource();
            _reading = new ReadingState("story", null);
            view.TimeSource = _time;
            view.AdvanceInput = _input;
            view.Reading = _reading;
            return view;
        }

        // Steps the routine up to `steps` frames; true if it finished.
        private static bool Step(IEnumerator routine, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                if (!routine.MoveNext())
                    return true;
            }
            return false;
        }

        [Test]
        public void Auto_AdvancesAfterDelay()
        {
            var view = CreateView(0.1f);
            _reading.Mode = ReadingMode.Auto;

            var routine = view.ShowText("Alice", Color.white, "Hi");

            // Typing ends in frame 2, which also starts the 1 s + 0.04 s × 2 = 1.08 s wait: 1.0 s waited after
            // frame 11, 1.1 s in frame 12.
            Assert.That(Step(routine, 11), Is.False, "too early");
            Assert.That(view.bodyText.text, Is.EqualTo("Hi"));
            Assert.That(Step(routine, 1), Is.True, "should move on without a click");
        }

        [Test]
        public void Skip_ReadLine_ShowsWholeAndMovesOn()
        {
            var view = CreateView(0.01f);
            _reading.Mode = ReadingMode.Skip;

            var routine = view.ShowText("Alice", Color.white, "A long line", alreadyRead: true);

            Assert.That(Step(routine, 1), Is.False);
            Assert.That(view.bodyText.text, Is.EqualTo("A long line"));
            Assert.That(Step(routine, 3), Is.False, "shorter than skipLineSeconds");
            Assert.That(Step(routine, 4), Is.True);
            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Skip));
        }

        [Test]
        public void Skip_UnreadLine_StopsSkip()
        {
            var view = CreateView(1f);
            _reading.Mode = ReadingMode.Skip;

            var routine = view.ShowText("Alice", Color.white, "Hi", alreadyRead: false);

            Assert.That(Step(routine, 10), Is.False, "waits for a click");
            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Normal));
            _input.Pending = true;
            Assert.That(Step(routine, 1), Is.True);
        }

        [Test]
        public void Skip_UnreadWithSkipUnread_MovesOn()
        {
            var view = CreateView(0.01f);
            _reading.Mode = ReadingMode.Skip;
            _reading.SkipUnread = true;

            var routine = view.ShowText("Alice", Color.white, "Hi", alreadyRead: false);

            Assert.That(Step(routine, 10), Is.True);
            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Skip));
        }

        [Test]
        public void ClickInAuto_StopsModeWithoutAdvancing()
        {
            var view = CreateView(0.1f);
            _reading.Mode = ReadingMode.Auto;
            var routine = view.ShowText("Alice", Color.white, "Hi");
            Step(routine, 3);

            _input.Pending = true;
            Assert.That(Step(routine, 30), Is.False, "the stopping click must not advance");
            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Normal));

            _input.Pending = true;
            Assert.That(Step(routine, 1), Is.True);
        }

        [Test]
        public void ClickInSkip_StopsMode()
        {
            var view = CreateView(0.01f);
            _reading.Mode = ReadingMode.Skip;
            var routine = view.ShowText("Alice", Color.white, "Hi", alreadyRead: true);
            Step(routine, 1);

            _input.Pending = true;
            Assert.That(Step(routine, 30), Is.False);
            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void ClickBetweenLines_StopsSkip()
        {
            var view = CreateView(0.01f);
            var button = new GameObject("Advance").AddComponent<UnityEngine.UI.Button>();
            _spawned.Add(button.gameObject);
            view.AdvanceInput = new ButtonAdvanceInputSource(button);
            _reading.Mode = ReadingMode.Skip;

            // The click lands while no line is waiting (a fade, a command between lines).
            button.onClick.Invoke();
            var routine = view.ShowText("Alice", Color.white, "Hi", alreadyRead: true);

            Assert.That(Step(routine, 30), Is.False, "the stopping click must not advance");
            Assert.That(_reading.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void Skip_UnreadLine_IsTyped()
        {
            var view = CreateView(0.01f);
            _reading.Mode = ReadingMode.Skip;

            var routine = view.ShowText("Alice", Color.white, "A long line", alreadyRead: false);
            Step(routine, 1);

            Assert.That(view.bodyText.text.Length, Is.LessThan("A long line".Length));
        }

        [Test]
        public void Auto_WaitsForTheVoiceToFinish()
        {
            var view = CreateView(0.1f);
            _reading.Mode = ReadingMode.Auto;

            // "Hi" types in 2 frames (0.2 s); the 2 s voice then has 1.8 s left, so the auto wait is
            // 1 + 1.8 = 2.8 s instead of 1.08 s — the line must still be up at 2.5 s and gone by 3.5 s.
            var routine = view.ShowText("Alice", Color.white, "Hi", voiceSeconds: 2f);

            Assert.That(Step(routine, 25), Is.False, "the voice is still playing");
            Assert.That(Step(routine, 10), Is.True, "the line moves on once the voice has ended");
        }

        [Test]
        public void Auto_ShortVoice_DoesNotLengthenTheWait()
        {
            var view = CreateView(0.1f);
            _reading.Mode = ReadingMode.Auto;

            var routine = view.ShowText("Alice", Color.white, "Hi", voiceSeconds: 0.1f);

            // The plain 1.08 s wait: done soon after frame 12, as in Auto_AdvancesAfterDelay.
            Assert.That(Step(routine, 8), Is.False, "too early");
            Assert.That(Step(routine, 8), Is.True, "a short clip must not slow auto down");
        }

        [Test]
        public void SkipStartedWhileWaiting_MovesOnFromReadLine()
        {
            var view = CreateView(0.01f);
            var routine = view.ShowText("Alice", Color.white, "Hi", alreadyRead: true);
            Assert.That(Step(routine, 50), Is.False, "normal mode waits");

            _reading.Mode = ReadingMode.Skip;

            Assert.That(Step(routine, 10), Is.True);
        }
    }
}
