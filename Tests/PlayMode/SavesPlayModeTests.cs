using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    // Autosave before a choice, quick save and quick load, and a stage thumbnail, on live frames.
    public class SavesPlayModeTests
    {
        private const string Story =
            "label start\n" +
            "bg room\n" +
            "> One\n" +
            "> Two\n" +
            "> Three\n" +
            "choice\n" +
            "\"Left\" -> left\n" +
            "\"Right\" -> right\n" +
            "label left\n" +
            "> Went left\n" +
            "label right\n" +
            "> Went right\n";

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
        private NovelScriptAsset _story;
        private ManualAdvance _advance;
        private DialogueBoxView _dialogueBox;
        private BackgroundPresenter _backgrounds;
        private Button[] _options;
        private Sprite _room;
        private Camera _camera;
        private NovelSaves _saves;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeSavesPlayMode_" + Guid.NewGuid());
            var texture = Track(new Texture2D(4, 4));
            _room = Track(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero));
            var backgroundLibrary = Track(ScriptableObject.CreateInstance<BackgroundLibrary>());
            backgroundLibrary.backgrounds = new[] { new BackgroundLibrary.Entry { id = "room", sprite = _room } };

            GameObject root = Track(new GameObject("SavesPlayModeScene"));
            _camera = Track(new GameObject("Camera")).AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.transform.position = new Vector3(0f, 0f, -10f);

            _dialogueBox = root.AddComponent<DialogueBoxView>();
            _dialogueBox.nameText = Track(new GameObject("Name")).AddComponent<TextMeshProUGUI>();
            _dialogueBox.bodyText = Track(new GameObject("Body")).AddComponent<TextMeshProUGUI>();
            _advance = new ManualAdvance();
            _dialogueBox.AdvanceInput = _advance;
            var dialogue = root.AddComponent<DialoguePresenter>();
            dialogue.dialogueBox = _dialogueBox;

            _backgrounds = root.AddComponent<BackgroundPresenter>();
            _backgrounds.library = backgroundLibrary;
            _backgrounds.backgroundSlotA = Track(new GameObject("BgA")).AddComponent<SpriteRenderer>();
            _backgrounds.backgroundSlotB = Track(new GameObject("BgB")).AddComponent<SpriteRenderer>();
            _backgrounds.cgSlot = Track(new GameObject("Cg")).AddComponent<SpriteRenderer>();
            _backgrounds.backgroundFadeSeconds = 0.05f;

            var choices = root.AddComponent<ChoiceView>();
            _options = new[] { OptionButton("Option0"), OptionButton("Option1") };
            choices.optionButtons = _options;

            _runner = root.AddComponent<NovelRunner>();
            _runner.dialogue = dialogue;
            _runner.choices = choices;
            _runner.backgrounds = _backgrounds;
            _runner.ReadLogStorage = new JsonReadLogStorage(_directory);
            _runner.ProgressStorage = new JsonProgressStorage(_directory);
            _runner.SettingsStorage = new JsonSettingsStorage(_directory);
            _runner.Settings.TextSpeed = 1f;
            _story = Track(ScriptableObject.CreateInstance<NovelScriptAsset>());
            _story.name = "story";
            _story.Source = Story;

            _saves = new NovelSaves(_runner, _story, new JsonSaveStorage(_directory), "playmode", new CameraThumbnailSource(_camera));
            var autoSave = root.AddComponent<AutoSave>();
            autoSave.runner = _runner;
            autoSave.Bind(_saves);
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

        private Button OptionButton(string name)
        {
            GameObject go = Track(new GameObject(name));
            var button = go.AddComponent<Button>();
            var label = new GameObject("Label");
            label.transform.SetParent(go.transform);
            label.AddComponent<TextMeshProUGUI>();
            go.SetActive(false);
            return button;
        }

        private string OptionText(int i) => _options[i].GetComponentInChildren<TMP_Text>(true).text;

        private bool OptionsShown => _options[0].gameObject.activeSelf && _options[1].gameObject.activeSelf;

        private static IEnumerator WaitUntilOrTimeout(Func<bool> condition, float timeoutSeconds = 5f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        private IEnumerator AdvanceTo(string text)
        {
            for (int i = 0; i < 10 && _dialogueBox.bodyText.text != text; i++)
            {
                _advance.Pending = true;
                yield return WaitUntilOrTimeout(() => !_advance.Pending);
                yield return null;
            }
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator AutoSaveBeforeChoice_LoadShowsSameOptions()
        {
            _runner.Prepare(_story);
            _runner.Begin();
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            yield return AdvanceTo("Three");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => OptionsShown);
            Assert.IsTrue(OptionsShown, "options shown");
            Assert.IsTrue(_saves.SlotExists("auto"), "autosaved before the choice");

            // Leave the run, as going back to the title does.
            _runner.Prepare(_story);
            yield return null;
            Assert.IsFalse(OptionsShown, "options cleared");

            SaveLoadResult result = _saves.Load("auto");
            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            _runner.Begin();
            yield return WaitUntilOrTimeout(() => OptionsShown);

            Assert.IsTrue(OptionsShown, "options shown again after load");
            Assert.AreEqual("Left", OptionText(0));
            Assert.AreEqual("Right", OptionText(1));

            _options[1].onClick.Invoke();
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Went right");
            Assert.AreEqual("Went right", _dialogueBox.bodyText.text, "the story goes on after the loaded choice");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator QuickLoad_MidRun()
        {
            var controlsObject = Track(new GameObject("QuickSave"));
            var controls = controlsObject.AddComponent<QuickSaveControls>();
            controls.keyboard = false;
            controls.Bind(_saves, _runner);

            _runner.Prepare(_story);
            _runner.Begin();
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");
            yield return AdvanceTo("Two");
            Assert.AreEqual("Two", _dialogueBox.bodyText.text);
            controls.QuickSave();
            yield return AdvanceTo("Three");
            Assert.AreEqual("Three", _dialogueBox.bodyText.text);

            controls.QuickLoad();
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Two");

            Assert.AreEqual("Two", _dialogueBox.bodyText.text, "back at the quick-saved line");
            Assert.IsTrue(_runner.IsRunning);
            yield return WaitUntilOrTimeout(() =>
                (_backgrounds.backgroundSlotA.sprite == _room && _backgrounds.backgroundSlotA.color.a > 0.99f) ||
                (_backgrounds.backgroundSlotB.sprite == _room && _backgrounds.backgroundSlotB.color.a > 0.99f));
            Assert.IsTrue(_backgrounds.backgroundSlotA.sprite == _room || _backgrounds.backgroundSlotB.sprite == _room,
                "background restored");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Thumbnail_FromLiveCamera()
        {
            _runner.Prepare(_story);
            _runner.Begin();
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "One");

            Assert.IsTrue(_saves.Save("slot"));
            byte[] bytes = _saves.Peek("slot").Data.Thumbnail;

            Assert.IsNotNull(bytes);
            var picture = Track(new Texture2D(2, 2));
            Assert.IsTrue(picture.LoadImage(bytes));
            Assert.AreEqual(320, picture.width);
        }
    }
}
