using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class NovelLanguagesTests
    {
        private readonly List<TextAsset> _files = new();

        [TearDown]
        public void TearDown()
        {
            foreach (TextAsset file in _files)
                Object.DestroyImmediate(file);
            _files.Clear();
        }

        private LanguageEntry Entry(string code, string name, string json)
        {
            var file = new TextAsset(json);
            _files.Add(file);
            return new LanguageEntry { code = code, name = name, file = file };
        }

        private NovelLanguages Languages(params LanguageEntry[] entries) => new("en", "English", entries);

        private NovelLanguages WithRussian() => Languages(Entry("ru", "Русский", "{\"greet\": \"Привет\"}"));

        [Test]
        public void StartsOnTheSource()
        {
            NovelLanguages languages = WithRussian();

            Assert.That(languages.CurrentCode, Is.EqualTo("en"));
            Assert.That(languages.CurrentTable, Is.Null);
            Assert.That(languages.Text("greet", "Hello"), Is.EqualTo("Hello"));
        }

        [Test]
        public void Available_ListsTheSourceFirst()
        {
            NovelLanguages languages = WithRussian();

            Assert.That(languages.Available.Select(o => o.Code), Is.EqualTo(new[] { "en", "ru" }));
            Assert.That(languages.Available.Select(o => o.Name), Is.EqualTo(new[] { "English", "Русский" }));
        }

        [Test]
        public void Select_Known_ChangesTextAndRaisesChangedOnce()
        {
            NovelLanguages languages = WithRussian();
            int raised = 0;
            languages.Changed += () => raised++;

            languages.Select("ru");

            Assert.That(raised, Is.EqualTo(1));
            Assert.That(languages.CurrentCode, Is.EqualTo("ru"));
            Assert.That(languages.CurrentTable, Is.Not.Null);
            Assert.That(languages.Text("greet", "Hello"), Is.EqualTo("Привет"));
        }

        [Test]
        public void Select_BackToTheSource_ShowsTheSource()
        {
            NovelLanguages languages = WithRussian();
            languages.Select("ru");

            languages.Select("en");

            Assert.That(languages.CurrentTable, Is.Null);
            Assert.That(languages.Text("greet", "Hello"), Is.EqualTo("Hello"));
        }

        [Test]
        public void Select_Same_RaisesNothing()
        {
            NovelLanguages languages = WithRussian();
            languages.Select("ru");
            int raised = 0;
            languages.Changed += () => raised++;

            languages.Select("ru");

            Assert.That(raised, Is.EqualTo(0));
        }

        [Test]
        public void Select_Unknown_ChangesNothing()
        {
            NovelLanguages languages = WithRussian();
            int raised = 0;
            languages.Changed += () => raised++;

            languages.Select("de");

            Assert.That(raised, Is.EqualTo(0));
            Assert.That(languages.CurrentCode, Is.EqualTo("en"));
        }

        [Test]
        public void Text_MissingKey_ShowsSourceAndWarnsOnce()
        {
            NovelLanguages languages = WithRussian();
            languages.Select("ru");
            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: .*'missing'"));

            Assert.That(languages.Text("missing", "Source"), Is.EqualTo("Source"));
            Assert.That(languages.Text("missing", "Source"), Is.EqualTo("Source"));

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void BrokenJson_WarnsOnceAndShowsSource()
        {
            NovelLanguages languages = Languages(Entry("ru", "Русский", "{not json"));
            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: .*'ru'"));

            languages.Select("ru");
            languages.Select("en");
            languages.Select("ru");

            Assert.That(languages.Text("greet", "Hello"), Is.EqualTo("Hello"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void EntryWithNoFile_ShowsSource()
        {
            NovelLanguages languages = Languages(new LanguageEntry { code = "ru", name = "Русский" });
            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: .*'ru' has no file"));

            languages.Select("ru");

            Assert.That(languages.Text("greet", "Hello"), Is.EqualTo("Hello"));
        }

        [Test]
        public void Resolve_PrefersTheStoredThenTheSystemThenTheSource()
        {
            NovelLanguages languages = Languages(Entry("ru", "Русский", "{}"), Entry("de", "Deutsch", "{}"));

            Assert.That(languages.Resolve("de", "ru"), Is.EqualTo("de"));
            Assert.That(languages.Resolve(null, "ru"), Is.EqualTo("ru"));
            Assert.That(languages.Resolve(null, "fr"), Is.EqualTo("en"));
            Assert.That(languages.Resolve(null, null), Is.EqualTo("en"));
        }

        [Test]
        public void Resolve_RemovedStoredLanguage_FallsToTheSystem()
        {
            NovelLanguages languages = WithRussian();

            Assert.That(languages.Resolve("de", "ru"), Is.EqualTo("ru"));
            Assert.That(languages.Resolve("de", "fr"), Is.EqualTo("en"));
        }

        [Test]
        public void Resolve_RegionalCodes()
        {
            Assert.That(Languages(Entry("pt-BR", "Português", "{}")).Resolve(null, "pt"), Is.EqualTo("pt-BR"));
            Assert.That(Languages(Entry("pt", "Português", "{}")).Resolve("PT", null), Is.EqualTo("pt"));
        }

        [Test]
        public void ExactCode_WinsOverTheSameLanguage()
        {
            NovelLanguages languages = Languages(Entry("pt", "Português", "{}"), Entry("pt-BR", "Português (Brasil)", "{}"));

            languages.Select("pt-BR");

            Assert.That(languages.CurrentCode, Is.EqualTo("pt-BR"));
            Assert.That(languages.Resolve("pt", null), Is.EqualTo("pt"));
        }

        [Test]
        public void Select_TakesARegionalOrOtherCaseCode()
        {
            NovelLanguages languages = WithRussian();

            languages.Select("RU");

            Assert.That(languages.CurrentCode, Is.EqualTo("ru"));
        }

        [Test]
        public void NoEntries_OnlyTheSource()
        {
            var languages = new NovelLanguages(null, null, new LanguageEntry[0]);

            Assert.That(languages.Available.Count, Is.EqualTo(1));
            Assert.That(languages.Text("k", "src"), Is.EqualTo("src"));
            Assert.That(languages.Resolve("ru", "de"), Is.Null);
        }

        [Test]
        public void Has_KnowsTheLanguages()
        {
            NovelLanguages languages = WithRussian();

            Assert.That(languages.Has("ru"), Is.True);
            Assert.That(languages.Has("EN"), Is.True);
            Assert.That(languages.Has("de"), Is.False);
            Assert.That(languages.Has(null), Is.False);
        }
    }

    public class LanguageCodesTests
    {
        [TestCase(SystemLanguage.Russian, "ru")]
        [TestCase(SystemLanguage.English, "en")]
        [TestCase(SystemLanguage.Portuguese, "pt")]
        [TestCase(SystemLanguage.ChineseSimplified, "zh")]
        [TestCase(SystemLanguage.Unknown, null)]
        public void FromSystem_GivesTwoLetters(SystemLanguage language, string expected)
        {
            Assert.That(LanguageCodes.FromSystem(language), Is.EqualTo(expected));
        }

        [TestCase("pt-BR", "PT", true)]
        [TestCase("ru", "ru", true)]
        [TestCase("pt", "es", false)]
        [TestCase(null, "en", false)]
        [TestCase("en", null, false)]
        public void Same_ComparesTheLanguagePart(string a, string b, bool expected)
        {
            Assert.That(LanguageCodes.Same(a, b), Is.EqualTo(expected));
        }
    }
}
