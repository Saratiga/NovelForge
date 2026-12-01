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

        private DialoguePresenter CreatePresenter(CharacterLibrary library, DialogueBoxView dialogueBox)
        {
            var go = CreateTracked("DialoguePresenter");
            var presenter = go.AddComponent<DialoguePresenter>();
            presenter.library = library;
            presenter.dialogueBox = dialogueBox;
            return presenter;
        }

        [Test]
        public void ShowLine_AllResolve_ShowsNameAndText()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(library, dialogueBox);

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", new ResolvedText("Hello!", null), false, 0f));

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.AreEqual(Color.red, dialogueBox.nameText.color);
            Assert.AreEqual("Hello!", dialogueBox.bodyText.text);
        }

        [Test]
        public void ShowLine_UnknownCharacterId_LogsErrorAndUsesIdAsFallbackName()
        {
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(library, dialogueBox);

            LogAssert.Expect(LogType.Error, "NovelForge: no character registered for id 'bob' — showing text without actor.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("bob", new ResolvedText("Hi.", null), false, 0f));

            Assert.AreEqual("bob", dialogueBox.nameText.text);
            Assert.AreEqual("Hi.", dialogueBox.bodyText.text);
        }

        [Test]
        public void ShowLine_MissingDialogueBox_LogsErrorAndDoesNotThrow()
        {
            var presenter = CreatePresenter(CreateLibrary(), null);

            LogAssert.Expect(LogType.Error, "NovelForge: DialoguePresenter is missing dialogueBox — skipping line.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", new ResolvedText("Hi.", null), false, 0f)));
        }

        [Test]
        public void ShowLine_MissingLibrary_LogsMissingLibraryErrorAndUsesIdAsFallbackName()
        {
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(null, dialogueBox);

            LogAssert.Expect(LogType.Error, "NovelForge: DialoguePresenter is missing library — showing text without actor.");
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("bob", new ResolvedText("Hi.", null), false, 0f));

            Assert.AreEqual("bob", dialogueBox.nameText.text);
            Assert.AreEqual("Hi.", dialogueBox.bodyText.text);
        }

        [Test]
        public void ShowLine_ForPlainTagLessDialogueLine_ThroughRealParserAndPlaybackController_LogsNoError()
        {
            var script = new ScriptCompiler().Compile("alice: Как дела?\n");
            var library = CreateLibrary();
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(library, dialogueBox);
            var context = new StoryContext { Dialogue = presenter };
            var controller = new PlaybackController(script, context);

            CoroutineTestUtil.RunToCompletion(controller.RunAll());

            Assert.AreEqual("Alice", dialogueBox.nameText.text);
            Assert.AreEqual("Как дела?", dialogueBox.bodyText.text);
        }

        [Test]
        public void ShowLine_NullCharacterId_ShowsTextWithEmptyNameAndNoError()
        {
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(CreateLibrary(), dialogueBox);

            CoroutineTestUtil.RunToCompletion(presenter.ShowLine(null, new ResolvedText("Rain.", null), false, 0f));

            Assert.AreEqual(string.Empty, dialogueBox.nameText.text);
            Assert.AreEqual("Rain.", dialogueBox.bodyText.text);
        }

        [Test]
        public void ResetView_ClearsTheDialogueBox()
        {
            var dialogueBox = CreateDialogueBox();
            var presenter = CreatePresenter(CreateLibrary(), dialogueBox);
            CoroutineTestUtil.RunToCompletion(presenter.ShowLine("alice", new ResolvedText("Hello!", null), false, 0f));

            presenter.ResetView();

            Assert.AreEqual(string.Empty, dialogueBox.nameText.text);
            Assert.AreEqual(string.Empty, dialogueBox.bodyText.text);
        }
    }
}
