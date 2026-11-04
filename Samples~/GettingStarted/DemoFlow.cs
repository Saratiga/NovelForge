using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEngine;
using UnityEngine.UI;

public class DemoFlow : MonoBehaviour
{
    private const string ScriptId = "getting-started";
    private const string AutoSlot = "auto";
    private const string QuickSlot = "quick";

    [SerializeField] private NovelRunner runner;
    [SerializeField] private NovelScriptAsset story;
    [SerializeField] private GameObject titleScreen;
    [SerializeField] private GameObject gameplayUi;
    [SerializeField] private GameObject saveLoadPanel;
    [SerializeField] private SaveLoadView saveLoadView;
    [SerializeField] private Button newGameButton;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button loadGameButton;
    [SerializeField] private Button saveButton;
    [SerializeField] private Button closeSaveLoadButton;
    [SerializeField] private AutoSave autoSave;
    [SerializeField] private QuickSaveControls quickSave;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private SettingsView settingsView;
    [SerializeField] private Button titleSettingsButton;
    [SerializeField] private Button gameSettingsButton;
    [SerializeField] private Button closeSettingsButton;
    // The slot ids on saveLoadView: the manual slots and the load-only autosave and quicksave rows. "Continue"
    // loads whichever of them was saved last.
    [SerializeField] private string[] slotIds = { "slot-0", "slot-1", AutoSlot, QuickSlot };

    private NovelSaves _saves;

    private void Awake()
    {
        newGameButton.onClick.AddListener(OnNewGame);
        continueButton.onClick.AddListener(OnContinue);
        loadGameButton.onClick.AddListener(OnOpenLoad);
        saveButton.onClick.AddListener(OnOpenSave);
        closeSaveLoadButton.onClick.AddListener(() => saveLoadPanel.SetActive(false));
        titleSettingsButton.onClick.AddListener(OpenSettings);
        gameSettingsButton.onClick.AddListener(OpenSettings);
        closeSettingsButton.onClick.AddListener(() => settingsPanel.SetActive(false));
        saveLoadView.OnSaveCompleted += () => saveLoadPanel.SetActive(false);
        saveLoadView.OnLoadSucceeded += OnLoadSucceeded;
        quickSave.LoadFailed += _ => OnOpenLoad();
        runner.OnFinished += ShowTitle;
    }

    private void Start()
    {
        _saves = new NovelSaves(runner, story, new JsonSaveStorage(), ScriptId, new CameraThumbnailSource(Camera.main));
        saveLoadView.Initialize(_saves);
        autoSave.Bind(_saves);
        quickSave.Bind(_saves, runner);
        settingsView.Bind(runner.Settings);
        ScreenModeSetting.Apply(runner.Settings.FullScreen);
        settingsPanel.SetActive(false);
        saveLoadPanel.SetActive(false);
        // "Play from label" in the editor goes straight to the story.
        if (runner.HasStartRequest)
            OnNewGame();
        else
            ShowTitle();
    }

    private void ShowTitle()
    {
        titleScreen.SetActive(true);
        gameplayUi.SetActive(false);
        SetStoryKeys(false);
        saveLoadPanel.SetActive(false);
        bool anySave = _saves.LatestSlot(slotIds) != null;
        continueButton.interactable = anySave;
        loadGameButton.interactable = anySave;
    }

    private void OnNewGame()
    {
        runner.Prepare(story);
        ShowGame();
        runner.Begin();
    }

    // The latest save of all slots; a save made before the story was edited opens the slot list with its warning.
    private void OnContinue()
    {
        string latest = _saves.LatestSlot(slotIds);
        if (latest == null)
            return;
        if (_saves.Load(latest).Status == SaveLoadStatus.Success)
            OnLoadSucceeded();
        else
            OnOpenLoad();
    }

    // NovelSaves checks a slot before it touches the running story, so the list opens over the game as it is.
    private void OnOpenLoad()
    {
        StopReadingModes();
        saveLoadPanel.SetActive(true);
        saveLoadView.ShowLoadMode();
    }

    private void OnOpenSave()
    {
        // Auto and skip would keep turning lines behind the save panel; the save would hold an unseen line.
        StopReadingModes();
        saveLoadPanel.SetActive(true);
        saveLoadView.ShowSaveMode();
    }

    private void OpenSettings() => settingsPanel.SetActive(true);

    private void StopReadingModes()
    {
        if (runner.Reading != null)
            runner.Reading.Mode = ReadingMode.Normal;
    }

    private void ShowGame()
    {
        titleScreen.SetActive(false);
        gameplayUi.SetActive(true);
        SetStoryKeys(true);
    }

    // Wheel, Ctrl, F5 and F9 act only while the story is on screen.
    private void SetStoryKeys(bool on)
    {
        var keys = runner.GetComponent<ReadingKeyboardInput>();
        if (keys != null)
            keys.enabled = on;
        quickSave.enabled = on;
    }

    private void OnLoadSucceeded()
    {
        saveLoadPanel.SetActive(false);
        ShowGame();
        runner.Begin();
    }
}
