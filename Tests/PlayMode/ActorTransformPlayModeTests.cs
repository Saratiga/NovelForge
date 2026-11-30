using System;
using System.Collections;
using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace NovelForge.PlayMode.Tests
{
    // A hand-wired scene (no StageFitter: the layout is pushed by hand) plays a story with actor
    // transforms through real frames: a line's 'at', a blocking 'move', a background 'nowait' move
    // and a rollback that puts the actor back.
    public class ActorTransformPlayModeTests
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
        private Transform _actorsRoot;
        private NovelScriptAsset _script;

        [SetUp]
        public void SetUp()
        {
            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "Alice";
            alice.displayName = "Alice";
            alice.poses = new[] { new CharacterDefinition.Pose { emotion = "happy", sprite = CreateSprite() } };
            var characters = ScriptableObject.CreateInstance<CharacterLibrary>();
            characters.characters = new[] { alice };
            _spawned.AddRange(new Object[] { alice, characters });

            GameObject root = Track(new GameObject("ActorTransformPlayModeScene"));

            _dialogueBox = root.AddComponent<DialogueBoxView>();
            _dialogueBox.nameText = Track(new GameObject("Name")).AddComponent<TextMeshProUGUI>();
            _dialogueBox.bodyText = Track(new GameObject("Body")).AddComponent<TextMeshProUGUI>();
            _dialogueBox.secondsPerCharacter = 0f;
            _advance = new ManualAdvance();
            _dialogueBox.AdvanceInput = _advance;

            var dialogue = root.AddComponent<DialoguePresenter>();
            dialogue.library = characters;
            dialogue.dialogueBox = _dialogueBox;

            _actorsRoot = Track(new GameObject("Actors")).transform;
            _actorsRoot.SetParent(root.transform);
            _actors = root.AddComponent<ActorPresenter>();
            _actors.library = characters;
            _actors.actorsRoot = _actorsRoot;
            // Left edge -8, width 16: x 0.25 -> -4, x 0.75 -> 4.
            _actors.ApplyLayout(new ActorLayout { LeftEdge = -8f, FloorY = 0f, VisibleWidth = 16f, VisibleHeight = 9f, BaseScale = 1f });

            _runner = root.AddComponent<NovelRunner>();
            _runner.dialogue = dialogue;
            _runner.actors = _actors;
            PlayModeStorages.UseMemory(_runner);
            _script = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _script.name = "transforms";
            _spawned.Add(_script);
            _runner.script = _script;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in _spawned)
                if (obj != null)
                    Object.Destroy(obj);
            _spawned.Clear();
        }

        private float AliceX => _actorsRoot.Find("Alice").position.x;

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

        // Only waits; the caller asserts afterwards. An assertion thrown inside a nested
        // enumerator is not reported reliably by the PlayMode runner and can hang the run.
        private static IEnumerator WaitUntilOrTimeout(Func<bool> condition, float timeoutSeconds = 5f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator LineTagsAndMove_PlaceTheActor_RollbackRestores()
        {
            _script.Source =
                "label start\n" +
                "Alice: Hi #happy at 0.25 @one\n" +
                "move Alice to 0.75 in 0.2\n" +
                "Alice: There @two\n" +
                "end good\n";
            _runner.Play();

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            Assert.AreEqual("Hi", _dialogueBox.bodyText.text, "the first line");
            Assert.AreEqual(-4f, AliceX, 0.05f, "the 'at' tag placed Alice");

            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "There");
            Assert.AreEqual(4f, AliceX, 0.05f, "the blocking move finished before the next line");

            Assert.IsTrue(_runner.Rollback(), "the rollback moves the story");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            Assert.AreEqual(-4f, AliceX, 0.05f, "the rollback put Alice back");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator MoveNowait_DoesNotHoldTheScript()
        {
            _script.Source =
                "label start\n" +
                "Alice: Hi #happy at 0.25 @one\n" +
                "move Alice to 0.75 in 5 nowait\n" +
                "Alice: There @two\n" +
                "end good\n";
            _runner.Play();

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "There");
            Assert.AreEqual("There", _dialogueBox.bodyText.text, "the story went on during the move");

            Assert.Less(AliceX, 3.9f, "the five-second move still runs while the story went on");
        }
    }
}
