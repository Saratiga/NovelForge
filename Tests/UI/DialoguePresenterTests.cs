using System;
using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class DialoguePresenterTests
    {
        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                UnityEngine.Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        private GameObject CreateTracked(string name)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go;
        }

        private DialogueBoxView CreateDialogueBox()
        {
            var go = CreateTracked("DialogueBoxView");
            var view = go.AddComponent<DialogueBoxView>();
            view.nameText = CreateTracked("Name").AddComponent<TextMeshProUGUI>();
            view.bodyText = CreateTracked("Body").AddComponent<TextMeshProUGUI>();
            view.secondsPerCharacter = 0.1f;
            view.TimeSource = new FakeDeltaTimeSource { DeltaTime = 1f };
            view.AdvanceInput = new FakeAdvanceInputSource { Pending = true };
            return view;
        }

        private ActorView CreateActorView()
        {
            var go = CreateTracked("ActorView");
            var view = go.AddComponent<ActorView>();
            view.spriteRenderer = go.AddComponent<SpriteRenderer>();
            view.fadeSeconds = 0.1f;
            view.TimeSource = new FakeDeltaTimeSource { DeltaTime = 1f };
            return view;
        }

        private static Sprite CreateSprite()
        {
            var texture = new Texture2D(4, 4);
            return Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);
        }

        private static CharacterLibrary CreateLibrary()
        {
            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "alice";
            alice.displayName = "Alice";
            alice.nameColor = Color.red;
            alice.poses = new[] { new CharacterDefinition.Pose { emotion = "happy", sprite = CreateSprite() } };

            var library = ScriptableObject.CreateInstance<CharacterLibrary>();
            library.characters = new[] { alice };
            return library;
        }

        private DialoguePresenter CreatePresenter(CharacterLibrary library, DialogueBoxView dialogueBox, ActorView leftSlot)
        {
            var go = CreateTracked("DialoguePresenter");
            var presenter = go.AddComponent<DialoguePresenter>();
            presenter.library = library;
            presenter.dialogueBox = dialogueBox;
            presenter.positionSlots = leftSlot == null
                ? Array.Empty<DialoguePresenter.PositionSlot>()
                : new[] { new DialoguePresenter.PositionSlot { position = "left", view = leftSlot } };
            return presenter;
        }

        [Test]
        public void ShowLine_AllResolve_ShowsActorSpriteThenText()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var actorView = CreateActorView();
            var presenter = CreatePresenter(library, dialogueBox, actorView);

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hello!", "happy", "left", false, 0f));

            Assert.IsNotNull(actorView.spriteRenderer.sprite);
            Assert.AreEqual(1f, actorView.spriteRenderer.color.a, 0.001f);
            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.AreEqual(Color.red, dialogueBox.nameText.color);
            Assert.AreEqual("Hello!", dialogueBox.bodyText.text);
        }

        [Test]
        public void ShowActor_AllResolve_ShowsSpriteWithoutTouchingDialogueBox()
        {
            var dialogueBox = CreateDialogueBox();
            var actorView = CreateActorView();
            var presenter = CreatePresenter(CreateLibrary(), dialogueBox, actorView);

            CoroutineTestUtil.RunToCompletion(presenter.ShowActor("alice", "happy", "left"));

            Assert.IsNotNull(actorView.spriteRenderer.sprite);
            Assert.AreEqual(1f, actorView.spriteRenderer.color.a, 0.001f);
            Assert.IsTrue(string.IsNullOrEmpty(dialogueBox.nameText.text));
            Assert.IsTrue(string.IsNullOrEmpty(dialogueBox.bodyText.text));
        }

        [Test]
        public void ShowActor_UnknownCharacter_LogsErrorAndShowsNothing()
        {
            var actorView = CreateActorView();
            var presenter = CreatePresenter(CreateLibrary(), CreateDialogueBox(), actorView);

            LogAssert.Expect(LogType.Error, "NovelForge: no character registered for id 'bob' — skipping actor.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowActor("bob", "happy", "left"));

            Assert.IsNull(actorView.spriteRenderer.sprite);
        }

        [Test]
        public void ShowLine_UnknownCharacterId_LogsErrorAndUsesIdAsFallbackName()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(library, dialogueBox, null);

            LogAssert.Expect(LogType.Error, "NovelForge: no character registered for id 'bob' — showing text without actor.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("bob", "Hi.", "happy", "left", false, 0f));

            Assert.AreEqual("bob", dialogueBox.nameText.text);
            Assert.AreEqual("Hi.", dialogueBox.bodyText.text);
        }

        [Test]
        public void ShowLine_UnknownEmotion_LogsErrorAndShowsCorrectName()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var actorView = CreateActorView();
            var presenter = CreatePresenter(library, dialogueBox, actorView);

            LogAssert.Expect(LogType.Error, "NovelForge: character 'alice' has no sprite for emotion 'angry' — leaving actor unchanged.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", "angry", "left", false, 0f));

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.IsNull(actorView.spriteRenderer.sprite);
        }

        // The position is optional in the script: a line with an emotion and no position stands in the centre.
        [TestCase(null)]
        [TestCase("")]
        public void ShowLine_NoPosition_UsesTheCentreSlot(string position)
        {
            var actorView = CreateActorView();
            var presenter = CreatePresenter(CreateLibrary(), CreateDialogueBox(), actorView);
            presenter.positionSlots = new[] { new DialoguePresenter.PositionSlot { position = "center", view = actorView } };

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", "happy", position, false, 0f));

            Assert.IsNotNull(actorView.spriteRenderer.sprite);
        }

        [Test]
        public void ShowLine_NoPositionAndASlotWithoutAName_KeepsThatSlot()
        {
            var unnamed = CreateActorView();
            var centre = CreateActorView();
            var presenter = CreatePresenter(CreateLibrary(), CreateDialogueBox(), unnamed);
            presenter.positionSlots = new[]
            {
                new DialoguePresenter.PositionSlot { position = "center", view = centre },
                new DialoguePresenter.PositionSlot { position = null, view = unnamed },
            };

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", "happy", null, false, 0f));

            Assert.IsNotNull(unnamed.spriteRenderer.sprite);
            Assert.IsNull(centre.spriteRenderer.sprite);
        }

        [Test]
        public void ShowLine_UnknownPosition_LogsErrorAndSkipsActor()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var actorView = CreateActorView();
            var presenter = CreatePresenter(library, dialogueBox, actorView);

            LogAssert.Expect(LogType.Error, "NovelForge: no position slot registered for 'center' — skipping actor display.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", "happy", "center", false, 0f));

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.IsNull(actorView.spriteRenderer.sprite);
        }

        [Test]
        public void ShowLine_MissingDialogueBox_LogsErrorAndDoesNotThrow()
        {
            var presenter = CreatePresenter(CreateLibrary(), null, null);

            LogAssert.Expect(LogType.Error, "NovelForge: DialoguePresenter is missing dialogueBox — skipping line.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", "happy", "left", false, 0f)));
        }

        [Test]
        public void ShowLine_MissingLibrary_LogsMissingLibraryErrorAndUsesIdAsFallbackName()
        {
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(null, dialogueBox, null);

            LogAssert.Expect(LogType.Error, "NovelForge: DialoguePresenter is missing library — showing text without actor.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("bob", "Hi.", "happy", "left", false, 0f));

            Assert.AreEqual("bob", dialogueBox.nameText.text);
            Assert.AreEqual("Hi.", dialogueBox.bodyText.text);
        }

        [Test]
        public void ShowLine_PositionSlotWithNoActorViewAssigned_LogsDistinctError()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(library, dialogueBox, null);
            presenter.positionSlots = new[] { new DialoguePresenter.PositionSlot { position = "left", view = null } };

            LogAssert.Expect(LogType.Error, "NovelForge: position slot 'left' has no ActorView assigned — skipping actor display.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", "happy", "left", false, 0f));

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
        }

        [Test]
        public void ShowLine_NullEmotion_DoesNotLogAndLeavesActorUntouched()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var actorView = CreateActorView();
            var presenter = CreatePresenter(library, dialogueBox, actorView);

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", null, "left", false, 0f));

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.AreEqual("Hi.", dialogueBox.bodyText.text);
            Assert.IsNull(actorView.spriteRenderer.sprite);
        }

        [Test]
        public void ShowLine_EmptyEmotion_DoesNotLogAndLeavesActorUntouched()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var actorView = CreateActorView();
            var presenter = CreatePresenter(library, dialogueBox, actorView);

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hi.", "", "left", false, 0f));

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.IsNull(actorView.spriteRenderer.sprite);
        }

        [Test]
        public void ShowLine_ForPlainTagLessDialogueLine_ThroughRealParserAndPlaybackController_LogsNoError()
        {
            var script = new ScriptCompiler().Compile("alice: Как дела?\n");
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(library, dialogueBox, null);
            var context = new StoryContext { Dialogue = presenter };
            var controller = new PlaybackController(script, context);

            CoroutineTestUtil.RunToCompletion(controller.RunAll());

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.AreEqual("Как дела?", dialogueBox.bodyText.text);
        }

        [Test]
        public void ResetView_HidesActorsAndClearsDialogueBox()
        {
            var dialogueBox = CreateDialogueBox();
            var actorView = CreateActorView();
            var presenter = CreatePresenter(CreateLibrary(), dialogueBox, actorView);
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", "Hello!", "happy", "left", false, 0f));

            presenter.ResetView();

            Assert.IsNull(actorView.spriteRenderer.sprite);
            Assert.AreEqual(0f, actorView.spriteRenderer.color.a, 0.001f);
            Assert.AreEqual(string.Empty, dialogueBox.nameText.text);
            Assert.AreEqual(string.Empty, dialogueBox.bodyText.text);
        }

        private ActorView CreateShownActorView()
        {
            var view = CreateActorView();
            CoroutineTestUtil.RunToCompletion(view.ShowSprite(CreateSprite()));
            return view;
        }

        [Test]
        public void HideActor_KnownSlot_FadesThatSlotOut()
        {
            var left = CreateShownActorView();
            var presenter = CreatePresenter(CreateLibrary(), CreateDialogueBox(), left);

            CoroutineTestUtil.RunToCompletion(presenter.HideActor("left"));

            Assert.IsNull(left.spriteRenderer.sprite);
        }

        [Test]
        public void HideActor_UnknownPosition_LogsErrorAndDoesNotThrow()
        {
            var presenter = CreatePresenter(CreateLibrary(), CreateDialogueBox(), CreateShownActorView());

            LogAssert.Expect(LogType.Error, "NovelForge: no position slot registered for 'right' — skipping hide.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.HideActor("right")));
        }

        [Test]
        public void HideAllActors_FadesEverySlotOutAtTheSameTime()
        {
            var left = CreateShownActorView();
            var right = CreateShownActorView();
            var presenter = CreatePresenter(CreateLibrary(), CreateDialogueBox(), left);
            presenter.positionSlots = new[]
            {
                new DialoguePresenter.PositionSlot { position = "left", view = left },
                new DialoguePresenter.PositionSlot { position = "right", view = right },
            };
            left.TimeSource = right.TimeSource = new FakeDeltaTimeSource { DeltaTime = 0.05f };

            var routine = presenter.HideAllActors();
            routine.MoveNext();

            Assert.AreEqual(0.5f, left.spriteRenderer.color.a, 0.001f);
            Assert.AreEqual(0.5f, right.spriteRenderer.color.a, 0.001f);
            CoroutineTestUtil.RunToCompletion(routine);
            Assert.IsNull(left.spriteRenderer.sprite);
            Assert.IsNull(right.spriteRenderer.sprite);
        }

        [Test]
        public void ShowLine_NullCharacterId_ShowsTextWithEmptyNameAndNoError()
        {
            var dialogueBox = CreateDialogueBox();
            var left = CreateActorView();
            var presenter = CreatePresenter(CreateLibrary(), dialogueBox, left);

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine(null, "Rain.", null, null, false, 0f));

            Assert.AreEqual(string.Empty, dialogueBox.nameText.text);
            Assert.AreEqual("Rain.", dialogueBox.bodyText.text);
            Assert.IsNull(left.spriteRenderer.sprite);
        }
    }
}
