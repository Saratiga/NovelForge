using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    // The flow when a panel or the code around it does something the buttons never would.
    public class NovelFlowEdgeTests
    {
        private FlowFixture _game;

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
        }

        private IEnumerator Playing()
        {
            _game = new FlowFixture();
            yield return null;
            _game.Flow.NewGame();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Panel_ClosedByReturnToTitle_SeesTheTitleAlreadyShowing()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);
            bool? titleShown = null;
            float? timeScale = null;
            _game.Menu.Closed += () =>
            {
                titleShown = _game.Title.activeSelf;
                timeScale = Time.timeScale;
            };

            _game.Flow.ReturnToTitle();

            Assert.That(titleShown, Is.True);
            Assert.That(timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator NewGame_WhileTheInterfaceIsHidden_BringsItBack()
        {
            yield return Playing();
            _game.Flow.ToggleUi();
            Assert.That(_game.Flow.UiHidden, Is.True);

            _game.Flow.NewGame();

            Assert.That(_game.Flow.UiHidden, Is.False);
            Assert.That(_game.Chrome.alpha, Is.EqualTo(1f));
            Assert.That(_game.Reveal.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator DestroyedOnlyPanel_LetsTheStoryRunAgain()
        {
            yield return Playing();
            _game.Flow.Open(_game.Extra);

            Object.Destroy(_game.Extra.gameObject);
            yield return null;
            yield return null;

            Assert.That(_game.Flow.TopPanel, Is.Null);
            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator DestroyedTopPanel_ShowsThePanelUnderIt()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);
            _game.Flow.Open(_game.Extra);

            Object.Destroy(_game.Extra.gameObject);
            yield return null;
            yield return null;

            Assert.That(_game.Flow.TopPanel, Is.SameAs(_game.Menu));
            Assert.That(_game.Menu.gameObject.activeSelf, Is.True);
        }

        // Called in the very frame the panel went: no frame has passed for the flow to notice.
        [UnityTest]
        public IEnumerator DestroyedPanel_DoesNotBreakCloseInTheSameFrame()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);
            _game.Flow.Open(_game.Extra);

            Object.DestroyImmediate(_game.Extra.gameObject);
            _game.Flow.Close();

            Assert.That(_game.Flow.TopPanel, Is.Null, "Close closes the menu: the destroyed panel is already gone");
            Assert.That(_game.Flow.IsPlaying, Is.True);
        }

        [UnityTest]
        public IEnumerator DestroyedPanel_DoesNotBreakReturnToTitle()
        {
            yield return Playing();
            _game.Flow.Open(_game.Extra);

            Object.DestroyImmediate(_game.Extra.gameObject);
            _game.Flow.ReturnToTitle();

            Assert.That(_game.Flow.IsOnTitle, Is.True);
            Assert.That(_game.Title.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator OpenLoad_WithTheSavePanelOpen_KeepsItsMode()
        {
            yield return Playing();
            _game.Flow.OpenMenu();
            _game.Flow.OpenSave();
            var slot = _game.Flow.saveLoadView.slots[0].button;
            Assert.That(slot.interactable, Is.True, "an empty slot takes a save");

            _game.Flow.OpenLoad();

            Assert.That(slot.interactable, Is.True, "load mode would turn the empty slot off");
        }

        [UnityTest]
        public IEnumerator OpenSave_WithTheLoadPanelUnderAnother_KeepsItsMode()
        {
            yield return Playing();
            _game.Flow.OpenMenu();
            _game.Flow.OpenLoad();
            _game.Flow.Open(_game.Extra);
            var slot = _game.Flow.saveLoadView.slots[0].button;
            Assert.That(slot.interactable, Is.False, "an empty slot has nothing to load");

            _game.Flow.OpenSave();

            Assert.That(slot.interactable, Is.False);
            Assert.That(_game.Flow.TopPanel, Is.SameAs(_game.Extra));
        }

        [UnityTest]
        public IEnumerator PanelOutsideTheList_ItsCloseButtonClosesIt()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);
            var unlisted = _game.Panel();

            _game.Flow.Open(unlisted);
            unlisted.closeButton.onClick.Invoke();

            Assert.That(_game.Flow.TopPanel, Is.SameAs(_game.Menu));
        }

        [UnityTest]
        public IEnumerator PanelOutsideTheList_OpenedTwice_ClosesOneStepAtATime()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);
            var unlisted = _game.Panel();
            _game.Flow.Open(unlisted);
            _game.Flow.Close();
            _game.Flow.Open(unlisted);

            unlisted.closeButton.onClick.Invoke();

            Assert.That(_game.Flow.TopPanel, Is.SameAs(_game.Menu), "the listener was added once");
        }

        // A panel opens in the middle of a frame and draws in that frame: Start would come a frame late.
        [UnityTest]
        public IEnumerator SafeAreaFitter_FitsAsSoonAsItIsEnabled()
        {
            _game = new FlowFixture();
            yield return null;
            var go = _game.Track(new GameObject("Fitted", typeof(RectTransform)));
            go.SetActive(false);
            var fitter = go.AddComponent<NovelForge.UI.SafeAreaFitter>();
            fitter.SafeAreaOverride = new Rect(Screen.width * 0.25f, 0f, Screen.width * 0.5f, Screen.height);

            go.SetActive(true);

            var rect = (RectTransform)go.transform;
            Assert.That(rect.anchorMin.x, Is.EqualTo(0.25f).Within(1e-3f));
            Assert.That(rect.anchorMax.x, Is.EqualTo(0.75f).Within(1e-3f));
        }

        [UnityTest]
        public IEnumerator ListedPanel_ClosesOneStepAtATime()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);
            _game.Flow.Open(_game.Extra);

            _game.Extra.closeButton.onClick.Invoke();

            Assert.That(_game.Flow.TopPanel, Is.SameAs(_game.Menu));
        }
    }
}
