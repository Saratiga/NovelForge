using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    // Text effects on a live scene: the resolved text (never the marker syntax) is what the box types,
    // skips/auto past, and what a save stores and replays; and the DialogueBoxView LateUpdate vertex
    // animation actually moves a character's vertices across real frames.
    public class TextEffectsPlayModeTests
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
        private string _saveDirectory;
        private NovelRunner _runner;
        private ManualAdvance _advance;
        private DialogueBoxView _dialogueBox;
        private NovelScriptAsset _script;
        private TMP_FontAsset _font;
        private TMP_Settings _tmpSettings;
        private object _previousTmpSettings;

        [SetUp]
        public void SetUp()
        {
            _saveDirectory = Path.Combine(Path.GetTempPath(), "NovelForgeTextEffectsPlayMode_" + Guid.NewGuid());

            // Install before any TextMeshProUGUI is created: TMP_Text.Awake reads TMP_Settings.
            InstallTmpSettings();

            var canvasObject = Track(new GameObject("Canvas", typeof(RectTransform)));
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.AddComponent<CanvasScaler>();

            _dialogueBox = canvasObject.AddComponent<DialogueBoxView>();
            _dialogueBox.nameText = Child<TextMeshProUGUI>(canvasObject.transform, "Name");
            _dialogueBox.bodyText = Child<TextMeshProUGUI>(canvasObject.transform, "Body");

            // Give the text a real font asset, so vertices/characters are generated and the
            // LateUpdate vertex animation can be observed.
            _font = CreateFont();
            if (_font != null)
            {
                _spawned.Add(_font);
                _dialogueBox.nameText.font = _font;
                _dialogueBox.bodyText.font = _font;
                _dialogueBox.nameText.fontSize = 36f;
                _dialogueBox.bodyText.fontSize = 36f;
            }

            _advance = new ManualAdvance();
            _dialogueBox.AdvanceInput = _advance;

            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "alice";
            alice.displayName = "Alice";
            var characters = ScriptableObject.CreateInstance<CharacterLibrary>();
            characters.characters = new[] { alice };
            _spawned.AddRange(new Object[] { alice, characters });

            var dialogue = canvasObject.AddComponent<DialoguePresenter>();
            dialogue.library = characters;
            dialogue.dialogueBox = _dialogueBox;

            _runner = canvasObject.AddComponent<NovelRunner>();
            _runner.dialogue = dialogue;
            PlayModeStorages.UseMemory(_runner);

            _script = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _script.name = "effects";
            _spawned.Add(_script);
            _runner.script = _script;
        }

        [TearDown]
        public void TearDown()
        {
            RestoreTmpSettings();
            foreach (Object obj in _spawned)
            {
                if (obj != null)
                    Object.Destroy(obj);
            }
            _spawned.Clear();
            if (Directory.Exists(_saveDirectory))
                Directory.Delete(_saveDirectory, recursive: true);
        }

        private T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private static T Child<T>(Transform parent, string name) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<T>() ?? go.AddComponent<T>();
        }

        // A system font is enough for the text mesh: the SDF atlas is generated on the fly in play mode.
        private static TMP_FontAsset CreateFont()
        {
            foreach (string family in new[] { "Arial", "Segoe UI", "Tahoma" })
            {
                TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(family, "Regular");
                if (font != null)
                    return font;
            }
            return null;
        }

        // The imported TMP Settings asset fails to resolve its script in this throwaway test
        // project (Resources.Load returns null), so a throwaway instance is installed for the
        // duration of the test only (test-only, no production changes).
        private void InstallTmpSettings()
        {
            _tmpSettings = ScriptableObject.CreateInstance<TMP_Settings>();
            _spawned.Add(_tmpSettings);
            FieldInfo instanceField = typeof(TMP_Settings).GetField("s_Instance", BindingFlags.NonPublic | BindingFlags.Static);
            FieldInfo versionField = typeof(TMP_Settings).GetField("assetVersion", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo fontSizeField = typeof(TMP_Settings).GetField("m_defaultFontSize", BindingFlags.NonPublic | BindingFlags.Instance);
            _previousTmpSettings = instanceField.GetValue(null);
            versionField.SetValue(_tmpSettings, "2");
            fontSizeField.SetValue(_tmpSettings, 36f);
            instanceField.SetValue(null, _tmpSettings);
        }

        private void RestoreTmpSettings()
        {
            typeof(TMP_Settings).GetField("s_Instance", BindingFlags.NonPublic | BindingFlags.Static)
                .SetValue(null, _previousTmpSettings);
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
        public IEnumerator Effects_TypeTheVisibleText()
        {
            Assert.NotNull(_font, "no system font available for the text mesh");

            _script.Source =
                "label start\n" +
                "alice: [wave]Hi[/wave]\n" +
                "end good\n";
            _runner.Prepare();
            _dialogueBox.secondsPerCharacter = 0.08f; // slow enough to observe the typewriter
            _runner.Begin();

            // The typewriter shows only prefixes of the resolved "Hi", never the marker syntax.
            float deadline = Time.realtimeSinceStartup + 5f;
            while (_dialogueBox.bodyText.text != "Hi" && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(_dialogueBox.bodyText.text, Does.Not.Contain("[wave]"), "visible text never shows the marker");
                Assert.That(_dialogueBox.bodyText.text, Does.Not.Contain("[/wave]"), "visible text never shows the closing marker");
                yield return null;
            }
            Assert.AreEqual("Hi", _dialogueBox.bodyText.text, "the typewriter reached the full visible text");

            // The LateUpdate animation must move a real vertex over a few frames.
            _dialogueBox.bodyText.ForceMeshUpdate();
            TMP_TextInfo info = _dialogueBox.bodyText.textInfo;
            Assert.Greater(info.characterCount, 0, "the text generated characters");
            Assert.IsTrue(info.characterInfo[0].isVisible, "the first character is visible");
            int vertex = info.characterInfo[0].vertexIndex;
            int material = info.characterInfo[0].materialReferenceIndex;
            Assert.AreEqual(0, material, "the primary mesh holds the first character");

            Vector3[] samples = new Vector3[5];
            yield return null; // one frame so the effect is active
            samples[0] = Vertex(vertex);
            for (int i = 1; i < samples.Length; i++)
            {
                yield return null;
                samples[i] = Vertex(vertex);
            }

            bool moved = false;
            for (int i = 1; i < samples.Length; i++)
            {
                if (samples[i] != samples[0])
                {
                    moved = true;
                    break;
                }
            }
            Assert.IsTrue(moved, "the wave moved the first character's vertex across frames");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Effects_SkipAndAuto_FinishOnTheVisibleLength()
        {
            _script.Source =
                "alice: [shake]Run[/shake]\n" +
                "end good\n";

            bool finished = false;
            _runner.OnFinished += () => finished = true;

            // Skip: the line shows whole at once and waits only skipLineSeconds, so it never hangs on the marker length.
            _runner.Prepare();
            _runner.Reading.SkipUnread = true;
            _runner.Reading.Mode = ReadingMode.Skip;
            _runner.Begin();
            yield return WaitUntilOrTimeout(() => finished, 5f);
            Assert.IsTrue(finished, "the [shake] line finished in skip without hanging");
            Assert.AreEqual("Run", _dialogueBox.bodyText.text, "skip shows the visible text");
            Assert.That(_dialogueBox.bodyText.text, Does.Not.Contain("[shake]"), "the marker never reaches the box");

            // Auto: the wait is the visible length ("Run" = 3), not the marker syntax length.
            _runner.Prepare();
            _dialogueBox.secondsPerCharacter = 0.01f;
            _dialogueBox.autoDelaySeconds = 0f;
            _dialogueBox.autoSecondsPerCharacter = 0.05f;
            _runner.Reading.Mode = ReadingMode.Auto;
            finished = false;
            _runner.Begin();
            yield return WaitUntilOrTimeout(() => finished, 5f);
            Assert.IsTrue(finished, "the [shake] line finished in auto without hanging");
            Assert.AreEqual("Run", _dialogueBox.bodyText.text, "auto shows the visible text");
            Assert.That(_dialogueBox.bodyText.text, Does.Not.Contain("[shake]"), "the marker never reaches the box");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator Effects_SaveRoundTrip_StoresNoMarkers()
        {
            _script.Source =
                "label start\n" +
                "alice: [wave]Hi[/wave]\n" +
                "alice: After\n" +
                "end good\n";
            _runner.Prepare();
            _runner.Begin();

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            Assert.AreEqual("Hi", _dialogueBox.bodyText.text, "the effected line shows without markers");

            // Save while the effected line is on screen: the save points at the line, and nothing stores marker text.
            var storage = new JsonSaveStorage(_saveDirectory);
            Assert.IsTrue(new SaveLoadController(_runner.Playback, _runner.Context, "effects", storage).SaveTo("slot"));
            Assert.That(_runner.Reading.History.Select(e => e.Text), Does.Not.Contain("[wave]Hi[/wave]"),
                "the history stores the resolved text");

            _runner.Prepare();
            SaveLoadResult result = new SaveLoadController(_runner.Playback, _runner.Context, "effects", storage).LoadInto("slot");
            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            _runner.Begin();

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            Assert.AreEqual("Hi", _dialogueBox.bodyText.text, "the replayed line shows without markers");
            Assert.That(_dialogueBox.bodyText.text, Does.Not.Contain("[wave]"), "the replayed line has no markers");

            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "After");
            Assert.AreEqual("After", _dialogueBox.bodyText.text, "the story continues after load");

            CollectionAssert.AreEqual(new[] { "Hi" }, _runner.Reading.History.Select(e => e.Text).ToArray(),
                "the replayed effected line is the only history entry");
        }

        private Vector3 Vertex(int vertex) => _dialogueBox.bodyText.mesh.vertices[vertex];
    }
}
