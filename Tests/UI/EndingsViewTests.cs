using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class EndingsViewTests
    {
        private GameObject _root;
        private EndingsView _view;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Endings");
            _view = _root.AddComponent<EndingsView>();
            var template = new GameObject("Row").AddComponent<TextMeshProUGUI>();
            template.transform.SetParent(_root.transform);
            var close = new GameObject("CloseButton");
            close.transform.SetParent(_root.transform);
            _view.rowTemplate = template;
            _view.hiddenText = "???";
            _view.endings = new[]
            {
                new EndingsView.Ending { id = "good", title = "Good" },
                new EndingsView.Ending { id = "bad", title = "Bad" },
            };
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        private string[] Rows() => _root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text).ToArray();

        [Test]
        public void ShowsTheTranslatedTitleAndHiddenText()
        {
            var file = new TextAsset("{\"ending.good\": \"Хороший\", \"ui.endingHidden\": \"Скрыто\"}");
            var languages = new NovelLanguages("en", "English", new[] { new LanguageEntry { code = "ru", name = "Русский", file = file } });
            languages.Select("ru");
            _view.Languages = languages;
            var progress = new PlayerProgress(null);
            progress.MarkEnding("good");

            _view.Show(progress);

            Assert.That(Rows(), Is.EqualTo(new[] { "Хороший", "Скрыто" }));
            Object.DestroyImmediate(file);
        }

        [Test]
        public void EmptyProgress_ShowsEveryRowHidden()
        {
            _view.Show(new PlayerProgress(null));

            Assert.That(Rows(), Is.EqualTo(new[] { "???", "???" }));
        }

        [Test]
        public void ReachedEnding_ShowsItsTitle()
        {
            var progress = new PlayerProgress(null);
            progress.MarkEnding("bad");

            _view.Show(progress);

            Assert.That(Rows(), Is.EqualTo(new[] { "???", "Bad" }));
        }

        [Test]
        public void ShowTwice_KeepsTheRowCount_AndFollowsProgress()
        {
            var progress = new PlayerProgress(null);
            _view.Show(progress);
            progress.MarkEnding("good");

            _view.Show(progress);

            Assert.That(Rows(), Is.EqualTo(new[] { "Good", "???" }));
        }

        [Test]
        public void NullProgress_ShowsEveryRowHidden()
        {
            _view.Show(null);

            Assert.That(Rows(), Is.EqualTo(new[] { "???", "???" }));
        }

        [Test]
        public void Rows_SitBeforeWhatFollowsTheTemplate()
        {
            _view.Show(new PlayerProgress(null));

            Assert.That(_root.transform.GetChild(1).name, Is.EqualTo("Ending0"));
            Assert.That(_root.transform.GetChild(2).name, Is.EqualTo("Ending1"));
            Assert.That(_root.transform.GetChild(_root.transform.childCount - 1).name, Is.EqualTo("CloseButton"));
        }

        [Test]
        public void Template_StaysHidden()
        {
            _view.Show(new PlayerProgress(null));

            Assert.That(_view.rowTemplate.gameObject.activeSelf, Is.False);
        }
    }
}
