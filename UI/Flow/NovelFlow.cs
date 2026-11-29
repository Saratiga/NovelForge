using System;
using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // The screens around the story: the title or the story underneath, and a stack of panels over them. Only the top
    // panel shows. NovelRunner stays unaware of all this. Saving and loading go through one NovelSaves: a load checks
    // the slot before it replaces the running story, so the load panel can be cancelled without touching it.
    public class NovelFlow : MonoBehaviour
    {
        public const string AutoSlotId = "auto";
        public const string QuickSlotId = "quick";

        [Serializable]
        public struct PanelOpener
        {
            public Button button;
            public NovelPanel panel;
        }

        [SerializeField] internal NovelRunner runner;
        [SerializeField] internal NovelScriptAsset story;
        [SerializeField] internal string scriptId;
        [SerializeField] internal string[] slotIds = new string[0];
        [SerializeField] internal NovelOrientation orientation;
        [SerializeField] internal GameObject titleScreen;
        [SerializeField] internal GameObject gameplayUi;
        [SerializeField] internal CanvasGroup storyLayer;
        [SerializeField] internal CanvasGroup chrome;
        [SerializeField] internal Button hideUiButton;
        [SerializeField] internal Button revealArea;
        [SerializeField] internal HistoryView history;
        [SerializeField] internal ReadingKeyboardInput readingKeyboard;
        [SerializeField] internal AutoSave autoSave;
        [SerializeField] internal QuickSaveControls quickSave;
        [SerializeField] internal NovelPanel menuPanel;
        [SerializeField] internal NovelPanel saveLoadPanel;
        [SerializeField] internal SaveLoadView saveLoadView;
        [SerializeField] internal NovelPanel settingsPanel;
        [SerializeField] internal SettingsView settingsView;
        // Optional: a game with no endings list or no CGs goes without.
        [SerializeField] internal NovelPanel endingsPanel;
        [SerializeField] internal EndingsView endingsView;
        [SerializeField] internal NovelPanel galleryPanel;
        [SerializeField] internal GalleryView galleryView;
        [SerializeField] internal Button galleryButton;
        // Every panel: the flow wires their close buttons and keeps those off the stack hidden.
        [SerializeField] internal NovelPanel[] panels = new NovelPanel[0];
        [SerializeField] internal PanelOpener[] openers = new PanelOpener[0];
        [SerializeField] internal Button newGameButton;
        [SerializeField] internal Button continueButton;
        [SerializeField] internal Button loadGameButton;
        [SerializeField] internal Button exitButton;
        [SerializeField] internal Button menuButton;
        [SerializeField] internal Button menuSaveButton;
        [SerializeField] internal Button menuLoadButton;
        [SerializeField] internal Button menuTitleButton;

        internal Action QuitAction = Application.Quit;

        private readonly List<NovelPanel> _stack = new();
        private readonly HashSet<NovelPanel> _wiredPanels = new();
        private bool _onTitle = true;
        private ISaveStorage _storage;
        private NovelSaves _saves;

        public bool IsOnTitle => _onTitle;

        // The story is on screen with nothing over it.
        public bool IsPlaying => !_onTitle && _stack.Count == 0;

        public NovelPanel TopPanel => _stack.Count > 0 ? _stack[_stack.Count - 1] : null;

        // The dialogue box, options and buttons are hidden so the player can see a whole CG.
        public bool UiHidden { get; private set; }

        // Every slot "Continue" chooses from: the autosave, the quicksave and the manual slots.
        public IReadOnlyList<string> AllSlotIds => new[] { AutoSlotId, QuickSlotId }.Concat(slotIds).ToList();

        // Defaults to save files in persistentDataPath. Tests set it after the scene loads.
        public ISaveStorage Storage
        {
            get => _storage ??= new JsonSaveStorage();
            set
            {
                _storage = value;
                _saves = null;
                BindSaves();
                // Tests swap the runner's settings storage before this; the panel follows the new settings.
                settingsView.Bind(runner.Settings, runner.Languages);
                if (_onTitle && _stack.Count == 0)
                    RefreshContinue();
            }
        }

        // Thumbnails come from the stage camera, so the interface is never in the picture.
        public NovelSaves Saves => _saves ??= new NovelSaves(runner, story, Storage, scriptId, Thumbnails());

        private void Awake()
        {
            string missing = MissingField();
            if (missing != null)
            {
                Debug.LogError($"NovelForge: NovelFlow has no '{missing}' — the screens will not work.");
                enabled = false;
                return;
            }

            // Esc is the flow's Back key, and Back closes history first. If the keyboard input closed it too, one press
            // would close history and open the menu.
            readingKeyboard.escapeClosesHistory = false;

            newGameButton.onClick.AddListener(NewGame);
            continueButton.onClick.AddListener(Continue);
            loadGameButton.onClick.AddListener(OpenLoad);
            menuButton.onClick.AddListener(OpenMenu);
            hideUiButton.onClick.AddListener(ToggleUi);
            revealArea.onClick.AddListener(ToggleUi);
            menuSaveButton.onClick.AddListener(OpenSave);
            menuLoadButton.onClick.AddListener(OpenLoad);
            menuTitleButton.onClick.AddListener(ReturnToTitle);
            foreach (NovelPanel panel in panels)
            {
                if (panel == null)
                    continue;
                panel.gameObject.SetActive(false);
                WireCloseButton(panel);
            }
            foreach (PanelOpener opener in openers)
            {
                NovelPanel panel = opener.panel;
                if (opener.button != null && panel != null)
                    opener.button.onClick.AddListener(() => Open(panel));
            }
            if (endingsPanel != null && endingsView != null)
                endingsPanel.Opened += () => endingsView.Show(runner.Progress);
            if (galleryPanel != null && galleryView != null)
            {
                galleryPanel.Opened += () => galleryView.Show(runner.Progress);
                galleryView.ViewRequested += Open;
            }
            saveLoadView.OnSaveCompleted += Close;
            saveLoadView.OnLoadSucceeded += OnLoadSucceeded;
            quickSave.Loaded += history.Close;
            // A quick slot that cannot be loaded (the story changed) opens the slot list with its warning.
            quickSave.LoadFailed += _ =>
            {
                OpenMenu();
                OpenLoad();
            };
            runner.OnFinished += ReturnToTitle;

#if UNITY_ANDROID
            exitButton.gameObject.SetActive(false);
            Screen.orientation = ScreenOrientation.AutoRotation;
            var (portrait, portraitDown, left, right) = AllowedRotation(orientation);
            Screen.autorotateToPortrait = portrait;
            Screen.autorotateToPortraitUpsideDown = portraitDown;
            Screen.autorotateToLandscapeLeft = left;
            Screen.autorotateToLandscapeRight = right;
#else
            exitButton.onClick.AddListener(() => QuitAction());
#endif
        }

        // The phone may turn over within the novel's orientation, never out of it.
        internal static (bool Portrait, bool PortraitDown, bool Left, bool Right) AllowedRotation(NovelOrientation orientation) =>
            orientation == NovelOrientation.Portrait ? (true, true, false, false) : (false, false, true, true);

        // A portrait novel keeps the window its author set: full screen on a wide monitor has no room for its layout.
        internal static bool AppliesScreenMode(NovelOrientation orientation) => orientation != NovelOrientation.Portrait;

        private void Start()
        {
            BindSaves();
            settingsView.Bind(runner.Settings, runner.Languages);
            saveLoadView.Languages = runner.Languages;
            if (endingsView != null)
                endingsView.Languages = runner.Languages;
            if (AppliesScreenMode(orientation) && !NovelShotTour.KeepsTheWindow(Environment.GetCommandLineArgs()))
                ScreenModeSetting.Apply(runner.Settings.FullScreen);
            // Read from the library, so adding the first CG needs no scene rebuild.
            if (galleryButton != null)
                galleryButton.gameObject.SetActive(galleryView != null && galleryView.HasCgs);
            ShowFirstScreen();
        }

        // "Play from label" in the editor goes straight to the story.
        private void ShowFirstScreen()
        {
            if (runner.HasStartRequest)
                NewGame();
            else
                ShowTitle();
        }

        private void Update()
        {
            ForgetDestroyedPanels();
            if (DesktopKeys.EscapeDown())
                Back();
            else if (DesktopKeys.HDown())
                ToggleUi();
        }

        private void OnDestroy() => Time.timeScale = 1f;

        public void NewGame()
        {
            runner.Prepare(story);
            if (runner.Playback == null)
            {
                // The story does not compile: back to the title rather than an empty screen.
                Debug.LogError("NovelForge: the story could not be prepared, returning to the title screen.");
                ShowTitle();
                return;
            }
            ShowStory();
            runner.Begin();
        }

        // The latest save of all slots. One made before the story was edited opens the slot list instead, where
        // that slot shows the warning and a second tap loads it anyway.
        public void Continue()
        {
            string latest = Saves.LatestSlot(AllSlotIds);
            if (latest == null)
                return;
            if (Saves.Load(latest).Status == SaveLoadStatus.Success)
                OnLoadSucceeded();
            else
                OpenLoad();
        }

        // Also the end of the story: Prepare stops the run and clears the stage and music behind the title. Leaving a
        // running story from the menu autosaves first, so "Continue" brings the player back to this very line.
        public void ReturnToTitle()
        {
            ForgetDestroyedPanels();
            if (TopPanel == menuPanel && runner.IsRunning)
                Saves.Save(AutoSlotId);
            runner.Prepare(story);
            ShowTitle();
        }

        public void Open(NovelPanel panel)
        {
            ForgetDestroyedPanels();
            if (panel == null || _stack.Contains(panel))
                return;
            WireCloseButton(panel);
            if (TopPanel != null)
                TopPanel.gameObject.SetActive(false);
            _stack.Add(panel);
            panel.gameObject.SetActive(true);
            Apply();
            panel.NotifyOpened();
        }

        // Closes the top panel; the one under it shows again.
        public void Close()
        {
            ForgetDestroyedPanels();
            NovelPanel top = TopPanel;
            if (top == null)
                return;
            _stack.RemoveAt(_stack.Count - 1);
            top.gameObject.SetActive(false);
            if (TopPanel != null)
                TopPanel.gameObject.SetActive(true);
            Apply();
            top.NotifyClosed();
        }

        // The Android back button and Esc: one step back from whatever is on top.
        public void Back()
        {
            ForgetDestroyedPanels();
            if (history.IsOpen)
                history.Close();
            else if (UiHidden)
                SetUiHidden(false);
            else if (_stack.Count > 0)
                Close();
            else if (!_onTitle)
                OpenMenu();
            else
                QuitAction();
        }

        public void ToggleUi()
        {
            ForgetDestroyedPanels();
            if (IsPlaying)
                SetUiHidden(!UiHidden);
        }

        public void OpenMenu()
        {
            ForgetDestroyedPanels();
            if (IsPlaying)
                Open(menuPanel);
        }

        // Already on the stack, the panel stays in the mode the player opened it for.
        public void OpenSave()
        {
            ForgetDestroyedPanels();
            if (_stack.Contains(saveLoadPanel))
                return;
            Open(saveLoadPanel);
            saveLoadView.ShowSaveMode();
        }

        // Over the title or over the paused game; the running story stays as it is until a load succeeds.
        public void OpenLoad()
        {
            ForgetDestroyedPanels();
            if (_stack.Contains(saveLoadPanel))
                return;
            Open(saveLoadPanel);
            saveLoadView.ShowLoadMode();
        }

        private void OnLoadSucceeded()
        {
            ShowStory();
            runner.Begin();
        }

        private void ShowTitle()
        {
            _onTitle = true;
            ShowOnlyTheScreen();
        }

        private void ShowStory()
        {
            _onTitle = false;
            if (UiHidden)
                SetUiHidden(false);
            ShowOnlyTheScreen();
        }

        // A panel hears it closed once the screen under it is in place, like after Close.
        private void ShowOnlyTheScreen()
        {
            _stack.RemoveAll(panel => panel == null);
            var closed = new List<NovelPanel>(_stack);
            closed.Reverse();
            _stack.Clear();
            foreach (NovelPanel panel in closed)
                panel.gameObject.SetActive(false);
            Apply();
            foreach (NovelPanel panel in closed)
                panel.NotifyClosed();
        }

        // A panel destroyed while on the stack is forgotten, and the one under it shows again.
        private void ForgetDestroyedPanels()
        {
            if (_stack.RemoveAll(panel => panel == null) == 0)
                return;
            if (TopPanel != null)
                TopPanel.gameObject.SetActive(true);
            Apply();
        }

        private void WireCloseButton(NovelPanel panel)
        {
            if (panel.closeButton != null && _wiredPanels.Add(panel))
                panel.closeButton.onClick.AddListener(Close);
        }

        // The picture of a save has no passing flash or shake in it.
        private CameraThumbnailSource Thumbnails() =>
            new(Camera.main, holdStage: () => runner.effects != null ? runner.effects.HoldCleanStage() : null);

        // Everything that follows from (title or story, stack, hidden interface) is set here and nowhere else.
        private void Apply()
        {
            bool playing = IsPlaying;
            if (UiHidden && !playing)
                SetUiHidden(false);
            bool titleShows = _onTitle && _stack.Count == 0;
            titleScreen.SetActive(titleShows);
            gameplayUi.SetActive(!_onTitle);
            // Panels over the story pause fades, waits and the typewriter; music keeps playing.
            Time.timeScale = !_onTitle && _stack.Count > 0 ? 0f : 1f;
            // Nothing behind a panel may take a click or a keyboard submit.
            storyLayer.interactable = playing;
            storyLayer.blocksRaycasts = playing;
            if (!playing)
            {
                // History belongs to the story on screen: it closes with it and never reappears over the next run.
                history.Close();
                StopReadingModes();
                ClearSelection();
            }
            UpdateStoryKeys();
            if (titleShows)
                RefreshContinue();
        }

        // While hidden, a full-screen reveal area sits over the story, so the tap that brings the interface
        // back reaches neither the advance area nor an option.
        private void SetUiHidden(bool hidden)
        {
            UiHidden = hidden;
            if (hidden)
            {
                history.Close();
                StopReadingModes();
                ClearSelection();
            }
            UpdateStoryKeys();
            chrome.alpha = hidden ? 0f : 1f;
            chrome.interactable = !hidden;
            chrome.blocksRaycasts = !hidden;
            revealArea.gameObject.SetActive(hidden);
        }

        // Auto and skip turn lines only on a story the player can see; a panel's paused time stops auto but not skip.
        private void StopReadingModes()
        {
            if (runner.Reading != null)
                runner.Reading.Mode = ReadingMode.Normal;
        }

        // Wheel, Ctrl, PageUp, F5 and F9 act only on a story the player can see.
        private void UpdateStoryKeys()
        {
            bool story = IsPlaying && !UiHidden;
            readingKeyboard.enabled = story;
            quickSave.enabled = story;
        }

        private static void ClearSelection()
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void BindSaves()
        {
            saveLoadView.Initialize(Saves);
            autoSave.Bind(Saves);
            quickSave.Bind(Saves, runner);
        }

        private void RefreshContinue()
        {
            continueButton.interactable = Saves.LatestSlot(AllSlotIds) != null;
            loadGameButton.interactable = AllSlotIds.Any(Storage.SlotExists);
        }

        private string MissingField()
        {
            if (runner == null) return nameof(runner);
            if (story == null) return nameof(story);
            if (titleScreen == null) return nameof(titleScreen);
            if (gameplayUi == null) return nameof(gameplayUi);
            if (storyLayer == null) return nameof(storyLayer);
            if (chrome == null) return nameof(chrome);
            if (hideUiButton == null) return nameof(hideUiButton);
            if (revealArea == null) return nameof(revealArea);
            if (history == null) return nameof(history);
            if (readingKeyboard == null) return nameof(readingKeyboard);
            if (autoSave == null) return nameof(autoSave);
            if (quickSave == null) return nameof(quickSave);
            if (menuPanel == null) return nameof(menuPanel);
            if (saveLoadPanel == null) return nameof(saveLoadPanel);
            if (saveLoadView == null) return nameof(saveLoadView);
            if (settingsView == null) return nameof(settingsView);
            if (newGameButton == null) return nameof(newGameButton);
            if (continueButton == null) return nameof(continueButton);
            if (loadGameButton == null) return nameof(loadGameButton);
            if (exitButton == null) return nameof(exitButton);
            if (menuButton == null) return nameof(menuButton);
            if (menuSaveButton == null) return nameof(menuSaveButton);
            if (menuLoadButton == null) return nameof(menuLoadButton);
            if (menuTitleButton == null) return nameof(menuTitleButton);
            return null;
        }
    }
}
