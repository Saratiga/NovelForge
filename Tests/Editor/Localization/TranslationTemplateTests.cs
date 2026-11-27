using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class TranslationTemplateTests
    {
        private const string Story =
            "label start\n" +
            "alice: Hi! #happy @greet left\n" +
            "> The sun sets.\n" +
            "choice\n" +
            "\"Yes\" @yes -> a\n" +
            "\"No\" -> a\n" +
            "label a\n" +
            "end demo\n";

        private readonly List<Object> _created = new();
        private NovelSetup _setup;
        private string _temp;

        private T Make<T>() where T : ScriptableObject
        {
            T made = ScriptableObject.CreateInstance<T>();
            _created.Add(made);
            return made;
        }

        [SetUp]
        public void SetUp()
        {
            _temp = Path.Combine(Path.GetTempPath(), "nf-template-" + System.Guid.NewGuid().ToString("N") + ".json");
            var alice = Make<CharacterDefinition>();
            alice.id = "alice";
            alice.displayName = "Alice";
            var characters = Make<CharacterLibrary>();
            characters.characters = new[] { alice };
            var theme = Make<NovelTheme>();
            theme.captions = NovelCaptions.English();
            var story = Make<NovelScriptAsset>();
            story.Source = Story;
            _setup = Make<NovelSetup>();
            _setup.title = "Demo";
            _setup.subtitle = "A demo";
            _setup.story = story;
            _setup.theme = theme;
            _setup.characters = characters;
            _setup.endings = new[] { new EndingsView.Ending { id = "demo", title = "The end" } };
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _created)
                Object.DestroyImmediate(made);
            _created.Clear();
            if (File.Exists(_temp))
                File.Delete(_temp);
        }

        private JObject Built(string existing = null) => JObject.Parse(TranslationTemplate.Build(_setup, existing));

        [Test]
        public void Order_IsTitleThenUiThenNamesThenEndingsThenLines()
        {
            List<string> keys = Built().Properties().Select(p => p.Name).ToList();

            Assert.That(keys.Take(2), Is.EqualTo(new[] { "title", "subtitle" }));
            int lastUi = keys.FindLastIndex(k => k.StartsWith("ui."));
            Assert.That(keys.IndexOf("name.alice"), Is.EqualTo(lastUi + 1));
            Assert.That(keys.IndexOf("ending.demo"), Is.EqualTo(lastUi + 2));
            Assert.That(keys.Skip(lastUi + 3), Is.EqualTo(new[] { "greet", "start_2", "yes", "start_4" }));
        }

        [Test]
        public void NewKey_TakesTheSourceText()
        {
            JObject built = Built();

            Assert.That((string)built["title"], Is.EqualTo("Demo"));
            Assert.That((string)built["ui.newGame"], Is.EqualTo("New game"));
            Assert.That((string)built["name.alice"], Is.EqualTo("Alice"));
            Assert.That((string)built["ending.demo"], Is.EqualTo("The end"));
            Assert.That((string)built["greet"], Is.EqualTo("Hi!"));
            Assert.That((string)built["start_2"], Is.EqualTo("The sun sets."));
            Assert.That((string)built["yes"], Is.EqualTo("Yes"));
        }

        [Test]
        public void ExistingTranslation_Stays()
        {
            JObject built = Built("{\"greet\": \"Привет!\", \"ui.newGame\": \"Новая игра\"}");

            Assert.That((string)built["greet"], Is.EqualTo("Привет!"));
            Assert.That((string)built["ui.newGame"], Is.EqualTo("Новая игра"));
            Assert.That((string)built["yes"], Is.EqualTo("Yes"));
        }

        [Test]
        public void StaleKey_StaysAtTheEnd_AndIsCounted()
        {
            JObject built = Built("{\"gone\": \"Старое\", \"greet\": \"Привет!\"}");

            Assert.That(built.Properties().Last().Name, Is.EqualTo("gone"));
            Assert.That((string)built["gone"], Is.EqualTo("Старое"));
            Assert.That(TranslationTemplate.StaleKeys, Is.EqualTo(1));
        }

        [Test]
        public void NoExisting_HasNoStaleKeys()
        {
            Built();

            Assert.That(TranslationTemplate.StaleKeys, Is.EqualTo(0));
        }

        [TestCase("")]
        [TestCase("   ")]
        public void EmptyExisting_IsFine(string existing)
        {
            Assert.That((string)Built(existing)["greet"], Is.EqualTo("Hi!"));
        }

        [Test]
        public void BrokenExistingJson_LogsOneErrorAndGivesNull()
        {
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*translation"));

            Assert.That(TranslationTemplate.Build(_setup, "{not json"), Is.Null);
        }

        [Test]
        public void NoCompile_LogsOneErrorAndGivesNull()
        {
            _setup.story.Source = "jump nowhere\n";
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*nowhere"));

            Assert.That(TranslationTemplate.Build(_setup, null), Is.Null);
        }

        [Test]
        public void SaveLoadFields_UseTheirOwnPrefix()
        {
            JObject built = Built();

            Assert.That((string)built["ui.saveLoad.empty"], Is.EqualTo(SaveLoadView.Texts.English.empty));
            Assert.That(built["ui.saveLoad"], Is.Null);
        }

        [Test]
        public void OptionPlaceholder_IsLeftOut()
        {
            Assert.That(Built()["ui.option"], Is.Null, "a choice writes its own text over it");
        }

        [Test]
        public void Output_IsLfAndReadableByLocalizationTable()
        {
            string json = TranslationTemplate.Build(_setup, null);

            Assert.That(json, Does.Not.Contain("\r"));
            Assert.That(LocalizationTable.FromJson(json).TryGetText("greet", out string text), Is.True);
            Assert.That(text, Is.EqualTo("Hi!"));
        }

        [Test]
        public void Write_MakesTheFile_WithoutAMark()
        {
            Assert.That(TranslationTemplate.Write(_setup, _temp), Is.True);

            Assert.That(File.ReadAllBytes(_temp)[0], Is.EqualTo((byte)'{'));
            Assert.That(JObject.Parse(File.ReadAllText(_temp))["greet"], Is.Not.Null);
        }

        [Test]
        public void Write_KeepsWhatTheFileHolds()
        {
            File.WriteAllText(_temp, "{\"greet\": \"Привет!\"}");

            TranslationTemplate.Write(_setup, _temp);

            Assert.That((string)JObject.Parse(File.ReadAllText(_temp))["greet"], Is.EqualTo("Привет!"));
        }

        [Test]
        public void Write_BrokenFile_IsLeftAlone()
        {
            File.WriteAllText(_temp, "{a typo");
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*translation"));

            Assert.That(TranslationTemplate.Write(_setup, _temp), Is.False);

            Assert.That(File.ReadAllText(_temp), Is.EqualTo("{a typo"));
        }

        // Task 15: the template compiles through the asset seam, so an entry that 'include's another
        // file contributes the included lines' keys too — the entry's own text alone would not compile.
        [Test]
        public void AnIncludeScript_GetsItsIncludedLinesAsKeys()
        {
            _setup.story.Source = "include \"part.nfscript\"\nlabel start\n> Main line.\n";
            _setup.story.EntryPath = "Assets/Demo/main.nfscript";
            _setup.story.IncludePaths = new List<string> { "Assets/Demo/part.nfscript" };
            _setup.story.IncludeTexts = new List<string> { "label part\n> Included line.\n" };

            JObject built = Built();

            Assert.That((string)built["part_1"], Is.EqualTo("Included line."));
            Assert.That((string)built["start_1"], Is.EqualTo("Main line."));
        }
    }
}
