using System.Collections;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    // Screens around the story on real frames: the panel stack, Back, the time scale and hiding the interface.
    public class NovelFlowPlayModeTests
    {
        private FlowFixture _game;

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
            NovelRunner.PendingStart = null;
        }

        private IEnumerator Started(System.Action<FlowFixture> beforeStart = null, string story = FlowFixture.DefaultStory)
        {
            _game = new FlowFixture(story, beforeStart);
            yield return null;
        }

        private IEnumerator Playing()
        {
            yield return Started();
            _game.Flow.NewGame();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Start_ShowsTheTitle()
        {
            yield return Started();

            Assert.That(_game.Flow.IsOnTitle, Is.True);
            Assert.That(_game.Flow.IsPlaying, Is.False);
            Assert.That(_game.Title.activeSelf, Is.True);
            Assert.That(_game.Gameplay.activeSelf, Is.False);
            Assert.That(_game.Flow.TopPanel, Is.Null);
        }

        [UnityTest]
        public IEnumerator NewGame_RunsTheStory()
        {
            yield return Playing();

            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(_game.Title.activeSelf, Is.False);
            Assert.That(_game.Gameplay.activeSelf, Is.True);
            Assert.That(_game.Runner.IsRunning, Is.True);
            Assert.That(_game.StoryLayer.blocksRaycasts, Is.True);
        }

        [UnityTest]
        public IEnumerator Open_OverStory_StopsTimeAndReadingModesAndKeys()
        {
            yield return Playing();
            _game.Runner.Reading.Mode = ReadingMode.Auto;

            _game.Flow.Open(_game.Menu);

            Assert.That(Time.timeScale, Is.EqualTo(0f));
            Assert.That(_game.Runner.Reading.Mode, Is.EqualTo(ReadingMode.Normal));
            Assert.That(_game.Keyboard.enabled, Is.False);
            Assert.That(_game.QuickSave.enabled, Is.False);
            Assert.That(_game.StoryLayer.blocksRaycasts, Is.False);
            Assert.That(_game.StoryLayer.interactable, Is.False);
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Menu));
            Assert.That(_game.Menu.gameObject.activeSelf, Is.True);
            Assert.That(_game.Flow.IsPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator Close_LastPanel_RunsTimeAgain()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);

            _game.Flow.Close();

            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(_game.Keyboard.enabled, Is.True);
            Assert.That(_game.QuickSave.enabled, Is.True);
            Assert.That(_game.StoryLayer.blocksRaycasts, Is.True);
            Assert.That(_game.Menu.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator Open_OverTitle_HidesTheTitle_AndCloseShowsIt()
        {
            yield return Started();

            _game.Flow.Open(_game.Settings);

            Assert.That(_game.Title.activeSelf, Is.False);
            Assert.That(_game.Gameplay.activeSelf, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));

            _game.Flow.Close();

            Assert.That(_game.Title.activeSelf, Is.True);
            Assert.That(_game.Settings.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator Panels_OnlyTheTopOneShows()
        {
            yield return Playing();
            _game.Flow.Open(_game.Menu);

            _game.Flow.Open(_game.Settings);

            Assert.That(_game.Menu.gameObject.activeSelf, Is.False);
            Assert.That(_game.Settings.gameObject.activeSelf, Is.True);

            _game.Flow.Close();

            Assert.That(_game.Menu.gameObject.activeSelf, Is.True);
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Menu));
            Assert.That(Time.timeScale, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator Panel_ReportsOpenedAndClosedOnce()
        {
            yield return Playing();
            int opened = 0, closed = 0;
            _game.Menu.Opened += () => opened++;
            _game.Menu.Closed += () => closed++;

            _game.Flow.Open(_game.Menu);
            _game.Flow.Open(_game.Settings);
            _game.Flow.Close();

            Assert.That(opened, Is.EqualTo(1));
            Assert.That(closed, Is.EqualTo(0));

            _game.Flow.Close();

            Assert.That(closed, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OpenSamePanelTwice_StaysOneEntry()
        {
            yield return Playing();

            _game.Flow.Open(_game.Menu);
            _game.Flow.Open(_game.Menu);
            _game.Flow.Close();

            Assert.That(_game.Flow.TopPanel, Is.Null);
            Assert.That(_game.Flow.IsPlaying, Is.True);
        }

        [UnityTest]
        public IEnumerator Close_WithNoPanel_DoesNothing()
        {
            yield return Playing();

            _game.Flow.Close();

            Assert.That(_game.Flow.IsPlaying, Is.True);
        }

        [UnityTest]
        public IEnumerator Back_GoesHistoryThenHiddenUiThenPanelThenMenu()
        {
            yield return Playing();
            _game.History.Open();
            Assert.That(_game.History.IsOpen, Is.True);

            _game.Flow.Back();
            Assert.That(_game.History.IsOpen, Is.False);
            Assert.That(_game.Flow.IsPlaying, Is.True);

            _game.Flow.ToggleUi();
            Assert.That(_game.Flow.UiHidden, Is.True);
            _game.Flow.Back();
            Assert.That(_game.Flow.UiHidden, Is.False);
            Assert.That(_game.Flow.IsPlaying, Is.True);

            _game.Flow.Back();
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Menu));

            _game.Flow.Open(_game.Settings);
            _game.Flow.Back();
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Menu));

            _game.Flow.Back();
            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(_game.QuitCount, Is.EqualTo(0));
        }

        // The flow owns Esc: if the keyboard input also closed history, one press would close it and open the menu.
        [UnityTest]
        public IEnumerator Flow_TakesEscapeFromTheReadingKeyboard()
        {
            yield return Started();

            Assert.That(_game.Keyboard.escapeClosesHistory, Is.False);
        }

        [UnityTest]
        public IEnumerator Back_OnTitle_Quits()
        {
            yield return Started();

            _game.Flow.Back();

            Assert.That(_game.QuitCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Back_WithPanelOverTitle_ClosesItWithoutQuitting()
        {
            yield return Started();
            _game.Flow.Open(_game.Settings);

            _game.Flow.Back();

            Assert.That(_game.Flow.TopPanel, Is.Null);
            Assert.That(_game.QuitCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator LoadPanelOverMenu_ClosesBackToMenu()
        {
            yield return Playing();
            _game.Flow.OpenMenu();

            _game.Flow.OpenLoad();
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.SaveLoad));

            _game.Flow.Close();

            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Menu));
            Assert.That(_game.Runner.IsRunning, Is.True);
        }

        [UnityTest]
        public IEnumerator SaveCompleted_ClosesTheSavePanel()
        {
            yield return Playing();
            _game.Flow.OpenMenu();
            _game.Flow.OpenSave();

            _game.Flow.saveLoadView.slots[0].button.onClick.Invoke();

            Assert.That(_game.Saves.SlotExists("slot-0"), Is.True);
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Menu));
        }

        [UnityTest]
        public IEnumerator LoadSucceeded_EmptiesTheStack()
        {
            yield return Playing();
            _game.Flow.Saves.Save("slot-0");
            _game.Flow.OpenMenu();
            _game.Flow.OpenLoad();

            _game.Flow.saveLoadView.slots[0].button.onClick.Invoke();
            yield return null;

            Assert.That(_game.Flow.TopPanel, Is.Null);
            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(_game.Menu.gameObject.activeSelf, Is.False);
            Assert.That(_game.SaveLoad.gameObject.activeSelf, Is.False);
            Assert.That(_game.Runner.IsRunning, Is.True);
        }

        [UnityTest]
        public IEnumerator LoadFromTitle_GoesToTheStory()
        {
            yield return Playing();
            _game.Flow.Saves.Save("slot-0");
            _game.Flow.ReturnToTitle();
            _game.Flow.OpenLoad();
            Assert.That(_game.Gameplay.activeSelf, Is.False);

            _game.Flow.saveLoadView.slots[0].button.onClick.Invoke();
            yield return null;

            Assert.That(_game.Flow.IsOnTitle, Is.False);
            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(_game.Title.activeSelf, Is.False);
            Assert.That(_game.Gameplay.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator StoryFinished_WithPanelOpen_EmptiesTheStackAndRestoresTime()
        {
            yield return Playing();
            yield return _game.AdvanceToChoice();
            _game.Options[0].onClick.Invoke();
            yield return null;
            // Time stops under a panel but the box's advance still runs; the story ends behind it.
            _game.Flow.Open(_game.Extra);
            yield return _game.AdvanceToEnd();
            yield return null;

            Assert.That(_game.Flow.IsOnTitle, Is.True);
            Assert.That(_game.Flow.TopPanel, Is.Null);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(_game.Extra.gameObject.activeSelf, Is.False);
            Assert.That(_game.Title.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator ReturnToTitle_FromMenu_AutosavesFirst()
        {
            yield return Playing();
            _game.Flow.OpenMenu();

            _game.Flow.ReturnToTitle();

            Assert.That(_game.Saves.SlotExists(NovelFlow.AutoSlotId), Is.True);
            Assert.That(_game.Flow.IsOnTitle, Is.True);
            Assert.That(_game.Flow.TopPanel, Is.Null);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(_game.Runner.IsRunning, Is.False);
        }

        [UnityTest]
        public IEnumerator StoryFinished_DoesNotAutosave()
        {
            yield return Playing();
            yield return _game.AdvanceToChoice();
            _game.Saves.Slots.Remove(NovelFlow.AutoSlotId);
            _game.Options[0].onClick.Invoke();
            yield return _game.AdvanceToEnd();
            yield return null;

            Assert.That(_game.Flow.IsOnTitle, Is.True);
            Assert.That(_game.Saves.SlotExists(NovelFlow.AutoSlotId), Is.False);
        }

        [UnityTest]
        public IEnumerator ToggleUi_HidesChrome_RevealAreaBringsItBack()
        {
            yield return Playing();

            _game.Flow.ToggleUi();

            Assert.That(_game.Flow.UiHidden, Is.True);
            Assert.That(_game.Chrome.alpha, Is.EqualTo(0f));
            Assert.That(_game.Chrome.blocksRaycasts, Is.False);
            Assert.That(_game.Reveal.gameObject.activeSelf, Is.True);
            Assert.That(_game.Keyboard.enabled, Is.False);

            _game.Reveal.onClick.Invoke();

            Assert.That(_game.Flow.UiHidden, Is.False);
            Assert.That(_game.Chrome.alpha, Is.EqualTo(1f));
            Assert.That(_game.Reveal.gameObject.activeSelf, Is.False);
            Assert.That(_game.Keyboard.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator Toggle_OnTitle_DoesNothing()
        {
            yield return Started();

            _game.Flow.ToggleUi();

            Assert.That(_game.Flow.UiHidden, Is.False);
        }

        [UnityTest]
        public IEnumerator Toggle_UnderAPanel_DoesNothing()
        {
            yield return Playing();
            _game.Flow.OpenMenu();

            _game.Flow.ToggleUi();

            Assert.That(_game.Flow.UiHidden, Is.False);
        }

        [UnityTest]
        public IEnumerator HasStartRequest_SkipsTheTitle()
        {
            yield return Started(game => NovelRunner.PendingStart = new StoryStartRequest
            {
                Script = game.Story,
                Position = new ScriptPosition { Label = "a", Offset = 0 },
            });

            Assert.That(_game.Flow.IsOnTitle, Is.False);
            Assert.That(_game.Runner.IsRunning, Is.True);
        }

        [UnityTest]
        public IEnumerator PrepareFails_GoesBackToTheTitle()
        {
            yield return Started(story: "jump nowhere\n");
            LogAssert.Expect(LogType.Error, new Regex("could not compile"));
            LogAssert.Expect(LogType.Error, new Regex("the story could not be prepared"));

            _game.Flow.NewGame();

            Assert.That(_game.Flow.IsOnTitle, Is.True);
            Assert.That(_game.Title.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator QuickLoadFailure_OpensMenuAndLoad()
        {
            yield return Playing();
            _game.Flow.Saves.Save(NovelFlow.QuickSlotId);
            _game.Story.Source = "label other\n> Other\n";
            _game.Runner.Prepare(_game.Story);
            LogAssert.Expect(LogType.Warning, new Regex("did not load"));

            _game.QuickSave.QuickLoad();

            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.SaveLoad));
            _game.Flow.Close();
            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Menu));
        }

        [UnityTest]
        public IEnumerator Continue_LoadsTheLatestSlot()
        {
            yield return Playing();
            yield return _game.AdvanceToChoice();
            _game.Flow.Saves.Save("slot-0");
            _game.Flow.ReturnToTitle();

            _game.Flow.Continue();
            yield return null;

            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(_game.Options[0].gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator Continue_WithChangedScript_OpensTheList()
        {
            yield return Playing();
            _game.Flow.Saves.Save("slot-0");
            _game.Flow.ReturnToTitle();
            _game.Story.Source = FlowFixture.DefaultStory.Replace("> One", "> Changed");

            _game.Flow.Continue();

            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.SaveLoad));
            Assert.That(_game.Flow.IsOnTitle, Is.True);
        }

        [UnityTest]
        public IEnumerator Title_ContinueAndLoad_FollowTheSlots()
        {
            yield return Started();

            Assert.That(_game.ContinueButton.interactable, Is.False);
            Assert.That(_game.LoadGameButton.interactable, Is.False);

            _game.Flow.NewGame();
            yield return null;
            _game.Flow.Saves.Save("slot-0");
            _game.Flow.ReturnToTitle();

            Assert.That(_game.ContinueButton.interactable, Is.True);
            Assert.That(_game.LoadGameButton.interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator Openers_OpenTheirPanel()
        {
            yield return Started();

            _game.ExtraOpener.onClick.Invoke();

            Assert.That(_game.Flow.TopPanel, Is.EqualTo(_game.Extra));
        }

        [UnityTest]
        public IEnumerator PanelCloseButton_Closes()
        {
            yield return Started();
            _game.Flow.Open(_game.Extra);

            _game.Extra.closeButton.onClick.Invoke();

            Assert.That(_game.Flow.TopPanel, Is.Null);
        }

        [UnityTest]
        public IEnumerator OnDestroy_RestoresTimeScale()
        {
            yield return Playing();
            _game.Flow.OpenMenu();
            Assert.That(Time.timeScale, Is.EqualTo(0f));

            Object.Destroy(_game.Flow.gameObject);
            yield return new WaitForSecondsRealtime(0.05f);

            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator MissingField_LogsOneLineAndDisablesTheFlow()
        {
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: NovelFlow has no 'story'"));

            yield return Started(game => game.Flow.story = null);

            Assert.That(_game.Flow.enabled, Is.False);
        }
    }
}
