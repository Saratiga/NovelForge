using System.Collections;
using System.Linq;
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
    // Endings and gallery panels inside NovelFlow, on real frames.
    public class GalleryPlayModeTests
    {
        private FlowFixture _game;
        private BackgroundLibrary _library;
        private Sprite _first;
        private Sprite _second;
        private GalleryView _gallery;
        private NovelPanel _galleryPanel;
        private NovelPanel _viewer;
        private Button _galleryButton;
        private EndingsView _endings;
        private NovelPanel _endingsPanel;

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
            if (_library != null)
                Object.Destroy(_library);
        }

        private Sprite NewSprite()
        {
            Texture2D texture = _game.Track(new Texture2D(4, 4));
            return _game.Track(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero));
        }

        private void Wire(FlowFixture game, bool withCgs, bool withNullSprite = false)
        {
            _game = game;
            _library = ScriptableObject.CreateInstance<BackgroundLibrary>();
            if (withCgs)
            {
                _first = NewSprite();
                _second = NewSprite();
                _library.cgs = withNullSprite
                    ? new[]
                    {
                        new BackgroundLibrary.Entry { id = "broken", sprite = null },
                        new BackgroundLibrary.Entry { id = "first", sprite = _first },
                    }
                    : new[]
                    {
                        new BackgroundLibrary.Entry { id = "first", sprite = _first },
                        new BackgroundLibrary.Entry { id = "second", sprite = _second },
                    };
            }

            _galleryPanel = game.Panel();
            _viewer = game.Panel();
            _galleryButton = game.Button(game.Title.transform);
            _gallery = _galleryPanel.gameObject.AddComponent<GalleryView>();
            _gallery.library = _library;
            RectTransform content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(_galleryPanel.transform);
            game.Track(content.gameObject);
            GameObject cellObject = game.Object();
            cellObject.transform.SetParent(content);
            var cell = cellObject.AddComponent<GalleryCellView>();
            cell.button = cellObject.AddComponent<Button>();
            cell.image = cellObject.AddComponent<Image>();
            cell.placeholder = game.Object();
            cell.placeholder.transform.SetParent(cellObject.transform);
            _gallery.content = content;
            _gallery.cellTemplate = cell;
            _gallery.viewerPanel = _viewer;
            _gallery.viewerImage = _viewer.gameObject.AddComponent<Image>();

            _endingsPanel = game.Panel();
            _endings = _endingsPanel.gameObject.AddComponent<EndingsView>();
            _endings.rowTemplate = game.Object().AddComponent<TextMeshProUGUI>();
            _endings.rowTemplate.transform.SetParent(_endingsPanel.transform);
            _endings.hiddenText = "???";
            _endings.endings = new[] { new EndingsView.Ending { id = "first", title = "First" } };

            game.Flow.galleryPanel = _galleryPanel;
            game.Flow.galleryView = _gallery;
            game.Flow.galleryButton = _galleryButton;
            game.Flow.endingsPanel = _endingsPanel;
            game.Flow.endingsView = _endings;
            game.Flow.panels = game.Flow.panels.Concat(new[] { _galleryPanel, _viewer, _endingsPanel }).ToArray();
            game.Flow.openers = game.Flow.openers.Concat(new[]
            {
                new NovelFlow.PanelOpener { button = _galleryButton, panel = _galleryPanel },
            }).ToArray();
        }

        private IEnumerator Started(bool withCgs = true, bool withNullSprite = false)
        {
            new FlowFixture(beforeStart: game => Wire(game, withCgs, withNullSprite));
            yield return null;
        }

        private GalleryCellView[] Cells() =>
            _gallery.content.GetComponentsInChildren<GalleryCellView>(false);

        [UnityTest]
        public IEnumerator SeenCell_ShowsItsSpriteAndOpens()
        {
            yield return Started();
            _game.Runner.Progress.MarkCg("first");

            _game.Flow.Open(_galleryPanel);

            GalleryCellView cell = Cells()[0];
            Assert.That(cell.image.sprite, Is.EqualTo(_first));
            Assert.That(cell.placeholder.activeSelf, Is.False);
            Assert.That(cell.button.interactable, Is.True);

            cell.button.onClick.Invoke();

            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_viewer));
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_first));
        }

        [UnityTest]
        public IEnumerator UnseenCell_ShowsThePlaceholderAndDoesNotOpen()
        {
            yield return Started();
            _game.Runner.Progress.MarkCg("first");

            _game.Flow.Open(_galleryPanel);

            GalleryCellView cell = Cells()[1];
            Assert.That(cell.image.sprite, Is.Null);
            Assert.That(cell.placeholder.activeSelf, Is.True);
            Assert.That(cell.button.interactable, Is.False);

            cell.button.onClick.Invoke();

            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_galleryPanel));
        }

        [UnityTest]
        public IEnumerator Back_FromTheViewer_ReturnsToTheGridThenTheTitle()
        {
            yield return Started();
            _game.Runner.Progress.MarkCg("first");
            _game.Flow.Open(_galleryPanel);
            Cells()[0].button.onClick.Invoke();

            _game.Flow.Back();

            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_galleryPanel));
            Assert.That(_galleryPanel.gameObject.activeSelf, Is.True);

            _game.Flow.Back();

            Assert.That(_game.Flow.TopPanel, Is.Null);
            Assert.That(_game.Title.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator Opening_RefreshesAfterANewCg()
        {
            yield return Started();
            _game.Flow.Open(_galleryPanel);
            Assert.That(Cells()[1].button.interactable, Is.False);
            _game.Flow.Close();
            _game.Runner.Progress.MarkCg("second");

            _game.Flow.Open(_galleryPanel);

            Assert.That(Cells().Length, Is.EqualTo(2));
            Assert.That(Cells()[1].image.sprite, Is.EqualTo(_second));
            Assert.That(Cells()[1].button.interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator ReturningFromTheViewer_KeepsTheCellsWorking()
        {
            yield return Started();
            _game.Runner.Progress.MarkCg("first");
            _game.Runner.Progress.MarkCg("second");
            _game.Flow.Open(_galleryPanel);
            Cells()[0].button.onClick.Invoke();
            _game.Flow.Back();

            Cells()[1].button.onClick.Invoke();

            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_second));
        }

        [UnityTest]
        public IEnumerator CgWithNullSprite_IsSkipped()
        {
            yield return Started(withNullSprite: true);
            _game.Runner.Progress.MarkCg("first");

            _game.Flow.Open(_galleryPanel);

            Assert.That(Cells().Length, Is.EqualTo(1));
            Assert.That(Cells()[0].image.sprite, Is.EqualTo(_first));
        }

        [UnityTest]
        public IEnumerator GalleryButton_ShowsOnlyWithCgs()
        {
            yield return Started();

            Assert.That(_gallery.HasCgs, Is.True);
            Assert.That(_galleryButton.gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator GalleryButton_HiddenWithoutCgs()
        {
            yield return Started(withCgs: false);

            Assert.That(_gallery.HasCgs, Is.False);
            Assert.That(_galleryButton.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator EndingsPanel_ShowsProgressWhenOpened()
        {
            yield return Started();
            _game.Runner.Progress.MarkEnding("first");

            _game.Flow.Open(_endingsPanel);

            TMP_Text[] rows = _endingsPanel.GetComponentsInChildren<TMP_Text>(false)
                .Where(t => t != _endings.rowTemplate && t.transform.parent == _endingsPanel.transform).ToArray();
            Assert.That(rows.Select(r => r.text), Does.Contain("First"));
        }

        [Test]
        public void GalleryWithoutALibrary_HasNoCgs()
        {
            var go = new GameObject("Gallery");
            var view = go.AddComponent<GalleryView>();

            Assert.That(view.HasCgs, Is.False);

            Object.Destroy(go);
        }
    }
}
