using System;
using System.Collections;
using System.Collections.Generic;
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
    // Plays the hand-wired scene of SaveLoadPlayModeTests through real frames and steps back on it:
    // lines, variables and the background, a replayed choice, gosub locals, skip and a line's voice.
    // Covers what EditMode cannot: rest points captured by coroutines actually running between frames.
    public class RollbackPlayModeTests
    {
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
        private NovelRunner _runner;
        private ManualAdvance _advance;
        private DialogueBoxView _dialogueBox;
        private ActorPresenter _actors;
        private BackgroundPresenter _backgrounds;
        private AudioPresenter _audio;
        private ChoiceView _choices;
        private NovelScriptAsset _script;
        private Sprite _roomSprite;
        private Sprite _parkSprite;
        private Sprite _aliceHappy;
        private AudioClip _theme;
        private AudioClip _voiceClip;

        [SetUp]
        public void SetUp()
        {
            _roomSprite = CreateSprite();
            _parkSprite = CreateSprite();
            _aliceHappy = CreateSprite();
            _theme = AudioClip.Create("theme", 44100, 1, 44100, false);
            _voiceClip = AudioClip.Create("line_voice", 44100 * 4, 1, 44100, false);
            _spawned.Add(_theme);
            _spawned.Add(_voiceClip);

            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "Alice";
            alice.displayName = "Alice";
            alice.poses = new[] { new CharacterDefinition.Pose { emotion = "happy", sprite = _aliceHappy } };
            var characters = ScriptableObject.CreateInstance<CharacterLibrary>();
            characters.characters = new[] { alice };
            var backgroundLibrary = ScriptableObject.CreateInstance<BackgroundLibrary>();
            backgroundLibrary.backgrounds = new[]
            {
                new BackgroundLibrary.Entry { id = "room", sprite = _roomSprite },
                new BackgroundLibrary.Entry { id = "park", sprite = _parkSprite },
            };
            var audioLibrary = ScriptableObject.CreateInstance<AudioLibrary>();
            audioLibrary.musicTracks = new[] { new AudioLibrary.Entry { id = "theme", clip = _theme } };
            audioLibrary.voiceClips = new[] { new AudioLibrary.Entry { id = "line_voice", clip = _voiceClip } };
            _spawned.AddRange(new Object[] { alice, characters, backgroundLibrary, audioLibrary });

            GameObject root = Track(new GameObject("NovelForgeRollbackPlayModeScene"));

            _dialogueBox = root.AddComponent<DialogueBoxView>();
            _dialogueBox.nameText = Track(new GameObject("Name")).AddComponent<TextMeshProUGUI>();
            _dialogueBox.bodyText = Track(new GameObject("Body")).AddComponent<TextMeshProUGUI>();
            _dialogueBox.secondsPerCharacter = 0f;
            _advance = new ManualAdvance();
            _dialogueBox.AdvanceInput = _advance;

            var actorsRoot = Track(new GameObject("Actors")).transform;
            actorsRoot.SetParent(root.transform);
            _actors = root.AddComponent<ActorPresenter>();
            _actors.library = characters;
            _actors.actorsRoot = actorsRoot;
            _actors.ApplyLayout(new ActorLayout { LeftEdge = -8f, FloorY = 0f, VisibleWidth = 16f, VisibleHeight = 9f, BaseScale = 1f });

            var dialogue = root.AddComponent<DialoguePresenter>();
            dialogue.library = characters;
            dialogue.dialogueBox = _dialogueBox;

            _backgrounds = root.AddComponent<BackgroundPresenter>();
            _backgrounds.library = backgroundLibrary;
            _backgrounds.backgroundSlotA = Track(new GameObject("BgA")).AddComponent<SpriteRenderer>();
            _backgrounds.backgroundSlotB = Track(new GameObject("BgB")).AddComponent<SpriteRenderer>();
            _backgrounds.cgSlot = Track(new GameObject("Cg")).AddComponent<SpriteRenderer>();
            _backgrounds.backgroundFadeSeconds = 0.05f;

            _audio = root.AddComponent<AudioPresenter>();
            _audio.library = audioLibrary;
            _audio.musicSourceA = Track(new GameObject("MusicA")).AddComponent<AudioSource>();
            _audio.musicSourceB = Track(new GameObject("MusicB")).AddComponent<AudioSource>();
            _audio.voiceSource = Track(new GameObject("Voice")).AddComponent<AudioSource>();
            _audio.musicCrossfadeSeconds = 0.05f;

            _choices = root.AddComponent<ChoiceView>();
            _choices.optionButtons = new[] { OptionButton(root.transform), OptionButton(root.transform) };

            _runner = root.AddComponent<NovelRunner>();
            _runner.dialogue = dialogue;
            _runner.choices = _choices;
            _runner.audio = _audio;
            _runner.backgrounds = _backgrounds;
            _runner.actors = _actors;
            // Memory storages: the player's real files stay out of the run.
            PlayModeStorages.UseMemory(_runner);
            _script = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _script.name = "rollback";
            _spawned.Add(_script);
            _runner.script = _script;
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
        }

        private void PlayStory(string story)
        {
            _script.Source = story;
            _runner.Play();
        }

        private T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private Sprite CreateSprite()
        {
            var texture = Track(new Texture2D(4, 4));
            return Track(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero));
        }

        private Button OptionButton(Transform parent)
        {
            GameObject go = Track(new GameObject("Option"));
            go.transform.SetParent(parent);
            Button button = go.AddComponent<Button>();
            var label = Track(new GameObject("Label"));
            label.transform.SetParent(go.transform);
            label.AddComponent<TextMeshProUGUI>();
            go.SetActive(false);
            return button;
        }

        // Only waits; the caller asserts afterwards. An assertion thrown inside a nested
        // enumerator is not reported reliably by the PlayMode runner and can hang the run.
        private static IEnumerator WaitUntilOrTimeout(Func<bool> condition, float timeoutSeconds = 5f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        private bool SpriteShown(SpriteRenderer renderer, Sprite sprite) =>
            renderer.sprite == sprite && renderer.color.a >= 0.999f;

        private bool BackgroundShows(Sprite sprite) =>
            SpriteShown(_backgrounds.backgroundSlotA, sprite) || SpriteShown(_backgrounds.backgroundSlotB, sprite);

        private bool OptionsShown => _choices.optionButtons[0].gameObject.activeSelf;

        private string OptionLabel(int index) =>
            _choices.optionButtons[index].GetComponentInChildren<TMP_Text>().text;

        private bool LineVoicePlays => _audio.voiceSource.clip == _voiceClip && _audio.voiceSource.isPlaying;

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Rollback_ReturnsToThePreviousLine()
        {
            PlayStory(
                "label start\n" +
                "bg room\n" +
                "music theme\n" +
                "> One @line_one\n" +
                "> Two @line_two\n" +
                "> Three @line_three\n" +
                "wait 2\n" +
                "> Four @line_four\n" +
                "end good\n");

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Two");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Three");
            Assert.AreEqual("Three", _dialogueBox.bodyText.text, "third line on screen");
            Assert.IsTrue(BackgroundShows(_roomSprite), "the room is shown before the rollback");

            Assert.IsTrue(_runner.CanRollback, "there is a previous rest point");
            Assert.IsTrue(_runner.Rollback(), "the rollback moves the story");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Two");
            Assert.AreEqual("Two", _dialogueBox.bodyText.text, "the previous line is shown again");
            Assert.IsTrue(BackgroundShows(_roomSprite), "the replayed scene shows the room");

            // The re-shown line captures its rest point again: the third line captures afresh and a
            // further back lands on the second line once more.
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Three");
            Assert.AreEqual("Three", _dialogueBox.bodyText.text, "the third line re-appears after the rollback");

            Assert.IsTrue(_runner.Rollback(), "a second rollback moves the story");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Two");
            Assert.AreEqual("Two", _dialogueBox.bodyText.text, "a further rollback lands on the second line again");

            // A back while the story moves between rest points (the 'wait' after the third line)
            // takes its record out of the buffer; the re-shown line must put its record back, or the
            // next back after advancing would skip it.
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Three");
            _advance.Pending = true;
            yield return null;
            yield return null;
            Assert.AreEqual("Three", _dialogueBox.bodyText.text, "the third line stays on screen during the wait");

            Assert.IsTrue(_runner.Rollback(), "the rollback while moving returns the last shown line");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Three");
            Assert.AreEqual("Three", _dialogueBox.bodyText.text, "the third line is re-shown");

            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Four");
            Assert.AreEqual("Four", _dialogueBox.bodyText.text, "the story goes on after the wait");
            Assert.IsTrue(_runner.Rollback(), "the rollback after the re-shown line");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Three");
            Assert.AreEqual("Three", _dialogueBox.bodyText.text,
                "the re-shown line captured again, so the back lands on it and not on the line before it");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Rollback_UndoesSetAndBackground()
        {
            PlayStory(
                "label start\n" +
                "bg room\n" +
                "> One @undo_one\n" +
                "set x = 1\n" +
                "bg park\n" +
                "> Two @undo_two\n" +
                "end good\n");

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Two");
            Assert.IsTrue(_runner.Context.Variables.TryGet("x", out _), "x is set before the rollback");
            Assert.AreEqual(1d, _runner.Context.Variables.GetNumber("x"));
            yield return WaitUntilOrTimeout(() => BackgroundShows(_parkSprite));
            Assert.IsTrue(BackgroundShows(_parkSprite), "the park is shown before the rollback");

            Assert.IsTrue(_runner.Rollback(), "the rollback moves the story");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            Assert.AreEqual("One", _dialogueBox.bodyText.text, "the first line is shown again");

            Assert.IsFalse(_runner.Context.Variables.TryGet("x", out _), "the 'set' between the lines is undone");
            yield return WaitUntilOrTimeout(() => BackgroundShows(_roomSprite));
            Assert.IsTrue(BackgroundShows(_roomSprite), "the first background is back");
            Assert.IsFalse(BackgroundShows(_parkSprite), "the second background is gone");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Rollback_ToAChoice_ReplaysIt()
        {
            PlayStory(
                "label start\n" +
                "> Before @choice_before\n" +
                "choice\n" +
                "\"Yes\" -> a\n" +
                "\"No\" -> b\n" +
                "label a\n" +
                "> A one @a_one\n" +
                "> A two @a_two\n" +
                "jump done\n" +
                "label b\n" +
                "> B one @b_one\n" +
                "> B two @b_two\n" +
                "label done\n" +
                "end good\n");

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Before");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => OptionsShown);
            Assert.IsTrue(OptionsShown, "the choice is shown");
            Assert.AreEqual("Yes", OptionLabel(0), "first option");
            Assert.AreEqual("No", OptionLabel(1), "second option");

            _choices.optionButtons[0].onClick.Invoke();
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "A one");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "A two");
            Assert.AreEqual("A two", _dialogueBox.bodyText.text, "the first branch's second line");

            // Line -> the first branch line -> the choice.
            Assert.IsTrue(_runner.Rollback(), "the line rolls back to the branch line");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "A one");
            Assert.AreEqual("A one", _dialogueBox.bodyText.text, "the branch line is replayed");

            Assert.IsTrue(_runner.Rollback(), "the branch line rolls back to the choice");
            yield return WaitUntilOrTimeout(() => OptionsShown);
            Assert.IsTrue(OptionsShown, "the options are on screen again");
            Assert.AreEqual("Yes", OptionLabel(0), "first option after the rollback");
            Assert.AreEqual("No", OptionLabel(1), "second option after the rollback");

            _choices.optionButtons[1].onClick.Invoke();
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "B one");
            Assert.AreEqual("B one", _dialogueBox.bodyText.text, "the other branch plays after the replayed choice");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Rollback_InsideGosub_RestoresTheLocals()
        {
            PlayStory(
                "label start\n" +
                "> Before @gosub_before\n" +
                "gosub sub(\"Alice\")\n" +
                "> After @gosub_after\n" +
                "end good\n" +
                "label sub\n" +
                "params name\n" +
                "> Hello {name} @gosub_hello\n" +
                "> Still {name} @gosub_still\n" +
                "return\n");

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Before");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hello Alice");
            Assert.AreEqual("Hello Alice", _dialogueBox.bodyText.text, "the parameter resolves in the subroutine");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Still Alice");
            Assert.AreEqual("Still Alice", _dialogueBox.bodyText.text, "the second line of the subroutine");

            Assert.IsTrue(_runner.Rollback(), "the rollback goes to the previous line in the subroutine");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hello Alice");
            Assert.AreEqual("Hello Alice", _dialogueBox.bodyText.text, "the restored frames still resolve the parameter");

            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Still Alice");
            Assert.AreEqual("Still Alice", _dialogueBox.bodyText.text, "the parameter survives advancing again");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Rollback_DuringSkip_StopsTheSkip()
        {
            PlayStory(
                "label start\n" +
                "> One @skip_one\n" +
                "> Two @skip_two\n" +
                "> Three @skip_three\n" +
                "> Four @skip_four\n" +
                "end good\n");

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            // A slow skip gives the test frames to stand on the second line before it moves on.
            _dialogueBox.skipLineSeconds = 0.3f;
            _runner.Reading.SkipUnread = true;
            _runner.Reading.Mode = ReadingMode.Skip;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Two");
            Assert.AreEqual("Two", _dialogueBox.bodyText.text, "the skip reached the second line");
            Assert.AreEqual(ReadingMode.Skip, _runner.Reading.Mode, "skip is running before the rollback");

            Assert.IsTrue(_runner.Rollback(), "the rollback moves the story during the skip");
            Assert.AreEqual(ReadingMode.Normal, _runner.Reading.Mode, "the rollback stops the skip");

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            Assert.AreEqual("One", _dialogueBox.bodyText.text, "the story waits on a line");
            Assert.IsTrue(_runner.IsRunning, "the story goes on after the rollback");

            // Normal mode waits for an advance: the line must stay put without one.
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.AreEqual("One", _dialogueBox.bodyText.text, "the line waits for an advance");
            Assert.AreEqual(ReadingMode.Normal, _runner.Reading.Mode);
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Rollback_ReplaysTheLinesVoice()
        {
            PlayStory(
                "label start\n" +
                "music theme\n" +
                "Alice: One @line_voice\n" +
                "Alice: Two\n" +
                "end good\n");

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            yield return WaitUntilOrTimeout(() => LineVoicePlays);
            Assert.IsTrue(LineVoicePlays, "the first line's voice plays");

            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Two");
            Assert.AreEqual("Two", _dialogueBox.bodyText.text, "the second line");
            Assert.IsFalse(LineVoicePlays, "the next line stops the voice");

            Assert.IsTrue(_runner.Rollback(), "the rollback moves the story");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            Assert.AreEqual("One", _dialogueBox.bodyText.text, "the voiced line is shown again");
            yield return WaitUntilOrTimeout(() => LineVoicePlays);
            Assert.IsTrue(LineVoicePlays, "the line's voice plays again");
            Assert.Less(_audio.voiceSource.time, 1f, "the voice starts the line's clip over from the beginning");
        }
    }
}
