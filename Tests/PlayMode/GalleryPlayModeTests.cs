using System.Collections;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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
        private GalleryViewerControls _controls;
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
            _gallery.previousButton = game.Button(_viewer.transform);
            _gallery.nextButton = game.Button(_viewer.transform);
            _controls = _viewer.gameObject.AddComponent<GalleryViewerControls>();
            _controls.gallery = _gallery;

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

        private IEnumerator ViewingTheFirstOfTwo()
        {
            yield return Started();
            _game.Runner.Progress.MarkCg("first");
            _game.Runner.Progress.MarkCg("second");
            _game.Flow.Open(_galleryPanel);
            Cells()[0].button.onClick.Invoke();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Viewer_NextAndPrevious_GoRoundTheSeenCgs()
        {
            yield return ViewingTheFirstOfTwo();

            _gallery.ViewNext();
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_second));
            _gallery.ViewNext();
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_first));
            _gallery.ViewPrevious();
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_second));
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_viewer), "still the same panel");
        }

        [UnityTest]
        public IEnumerator Viewer_SkipsWhatWasNotSeen()
        {
            yield return Started();
            Sprite hidden = NewSprite();
            _library.cgs = new[]
            {
                new BackgroundLibrary.Entry { id = "first", sprite = _first },
                new BackgroundLibrary.Entry { id = "hidden", sprite = hidden },
                new BackgroundLibrary.Entry { id = "second", sprite = _second },
            };
            _game.Runner.Progress.MarkCg("first");
            _game.Runner.Progress.MarkCg("second");
            _game.Flow.Open(_galleryPanel);
            Cells()[0].button.onClick.Invoke();

            _gallery.ViewNext();

            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_second));
        }

        [UnityTest]
        public IEnumerator Viewer_StartsAtTheCellClicked()
        {
            yield return Started();
            _game.Runner.Progress.MarkCg("first");
            _game.Runner.Progress.MarkCg("second");
            _game.Flow.Open(_galleryPanel);

            Cells()[1].button.onClick.Invoke();
            _gallery.ViewNext();

            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_first));
        }

        [UnityTest]
        public IEnumerator Viewer_OneSeenCg_HasNoArrows()
        {
            yield return Started();
            _game.Runner.Progress.MarkCg("first");
            _game.Flow.Open(_galleryPanel);
            Cells()[0].button.onClick.Invoke();
            yield return null;

            Assert.That(_gallery.previousButton.gameObject.activeSelf, Is.False);
            Assert.That(_gallery.nextButton.gameObject.activeSelf, Is.False);
            _gallery.ViewNext();
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_first));
        }

        [UnityTest]
        public IEnumerator Viewer_Arrows_ChangeThePicture()
        {
            yield return ViewingTheFirstOfTwo();

            Assert.That(_gallery.nextButton.gameObject.activeSelf, Is.True);
            _gallery.nextButton.onClick.Invoke();
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_second));
            _gallery.previousButton.onClick.Invoke();
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_first));
        }

        [UnityTest]
        public IEnumerator Viewer_ArrowsAddOneListenerEach()
        {
            yield return ViewingTheFirstOfTwo();
            _game.Flow.Close();
            yield return null;
            Cells()[0].button.onClick.Invoke();
            yield return null;

            _gallery.nextButton.onClick.Invoke();

            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_second), "one press is one picture");
        }

        [UnityTest]
        public IEnumerator Viewer_Swipe_TurnsThePictureAndDoesNotClose()
        {
            yield return ViewingTheFirstOfTwo();
            var drag = new PointerEventData(null) { eligibleForClick = true, pressPosition = new Vector2(800f, 300f), position = new Vector2(200f, 300f) };

            _controls.OnBeginDrag(drag);
            _controls.OnEndDrag(drag);

            Assert.That(drag.eligibleForClick, Is.False, "the viewer's close button must not take this as a click");
            Assert.That(_gallery.viewerImage.sprite, Is.EqualTo(_second));
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_viewer));
        }

        [TestCase(-300f, 0f, 1)]
        [TestCase(300f, 0f, -1)]
        [TestCase(-30f, 0f, 0)]
        [TestCase(-300f, -500f, 0)]
        public void SwipeStep_ReadsADragAcrossTheScreen(float x, float y, int expected)
        {
            Assert.That(GalleryViewerControls.SwipeStep(new Vector2(x, y), 1000f), Is.EqualTo(expected));
        }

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
