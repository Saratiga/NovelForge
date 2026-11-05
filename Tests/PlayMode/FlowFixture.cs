using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using NovelForge.Runtime;
using NovelForge.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NovelForge.PlayMode.Tests
{
    // A NovelFlow wired by hand over a real runner: title, story layer, chrome, history and three panels.
    internal sealed class FlowFixture : IDisposable
    {
        public const string DefaultStory =
            "label start\n" +
            "> One\n" +
            "> Two\n" +
            "choice\n" +
            "\"A\" -> a\n" +
            "\"B\" -> b\n" +
            "label a\n" +
            "> End A\n" +
            "end first\n" +
            "label b\n" +
            "> End B\n" +
            "end second\n";

        internal class ManualAdvance : IAdvanceInputSource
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

        internal class MemorySaves : ISaveStorage
        {
            public readonly Dictionary<string, string> Slots = new();

            public bool Save(string slotId, SaveData data)
            {
                data.SchemaVersion = JsonSaveStorage.CurrentSchemaVersion;
                Slots[slotId] = JsonConvert.SerializeObject(data);
                return true;
            }

            public SaveLoadResult Load(string slotId) =>
                Slots.TryGetValue(slotId, out string json)
                    ? new SaveLoadResult { Status = SaveLoadStatus.Success, Data = JsonConvert.DeserializeObject<SaveData>(json) }
                    : new SaveLoadResult { Status = SaveLoadStatus.NotFound };

            public bool SlotExists(string slotId) => Slots.ContainsKey(slotId);
        }

        private readonly List<Object> _spawned = new();

        public readonly NovelScriptAsset Story;
        public readonly NovelFlow Flow;
        public readonly NovelRunner Runner;
        public readonly ManualAdvance Advance = new();
        public readonly MemorySaves Saves = new();
        public readonly GameObject Title;
        public readonly GameObject Gameplay;
        public readonly CanvasGroup StoryLayer;
        public readonly CanvasGroup Chrome;
        public readonly HistoryView History;
        public readonly NovelPanel Menu;
        public readonly NovelPanel SaveLoad;
        public readonly NovelPanel Settings;
        public readonly NovelPanel Extra;
        public readonly Button ExtraOpener;
        public readonly Button[] Options;
        public readonly QuickSaveControls QuickSave;
        public readonly ReadingKeyboardInput Keyboard;
        public readonly Button Reveal;
        public readonly Button ContinueButton;
        public readonly Button LoadGameButton;
        public int QuitCount;

        public FlowFixture(string story = DefaultStory, Action<FlowFixture> beforeStart = null)
        {
            Story = Track(ScriptableObject.CreateInstance<NovelScriptAsset>());
            Story.Source = story;

            // Inactive until wired: Awake runs on activation and reads the fields.
            GameObject root = Object();
            root.SetActive(false);

            GameObject stageCamera = Object();
            stageCamera.AddComponent<Camera>().orthographic = true;
            stageCamera.tag = "MainCamera";

            Title = Object();
            Gameplay = Object();
            StoryLayer = Object().AddComponent<CanvasGroup>();
            StoryLayer.transform.SetParent(Gameplay.transform);
            Chrome = Object().AddComponent<CanvasGroup>();
            Chrome.transform.SetParent(StoryLayer.transform);

            var box = root.AddComponent<DialogueBoxView>();
            box.nameText = Object().AddComponent<TextMeshProUGUI>();
            box.bodyText = Object().AddComponent<TextMeshProUGUI>();
            box.secondsPerCharacter = 0f;
            box.AdvanceInput = Advance;
            var dialogue = root.AddComponent<DialoguePresenter>();
            dialogue.dialogueBox = box;
            dialogue.positionSlots = new DialoguePresenter.PositionSlot[0];

            var choices = root.AddComponent<ChoiceView>();
            Options = new[] { Button(Chrome.transform, true), Button(Chrome.transform, true) };
            choices.optionButtons = Options;

            History = Object().AddComponent<HistoryView>();
            History.transform.SetParent(Chrome.transform);
            History.panel = Object();
            History.panel.transform.SetParent(History.transform);
            History.content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            Track(History.content.gameObject);
            History.entryTemplate = Object().AddComponent<HistoryEntryView>();
            History.panel.SetActive(false);

            Runner = root.AddComponent<NovelRunner>();
            Runner.script = Story;
            Runner.dialogue = dialogue;
            Runner.choices = choices;
            Runner.history = History;
            Keyboard = root.AddComponent<ReadingKeyboardInput>();
            Keyboard.history = History;
            Runner.readingKeyboard = Keyboard;
            PlayModeStorages.UseMemory(Runner);

            QuickSave = root.AddComponent<QuickSaveControls>();
            QuickSave.keyboard = false;
            var autoSave = root.AddComponent<AutoSave>();
            autoSave.runner = Runner;

            Menu = Panel();
            SaveLoad = Panel();
            Settings = Panel();
            Extra = Panel();
            ExtraOpener = Button(Title.transform);

            var saveLoadView = SaveLoad.gameObject.AddComponent<SaveLoadView>();
            saveLoadView.slots = new[]
            {
                new SaveLoadView.SlotUI
                {
                    slotId = "slot-0",
                    button = Button(SaveLoad.transform),
                    label = Object().AddComponent<TextMeshProUGUI>(),
                },
            };

            Reveal = Button(StoryLayer.transform, true);
            ContinueButton = Button(Title.transform);
            LoadGameButton = Button(Title.transform);

            Flow = root.AddComponent<NovelFlow>();
            Flow.runner = Runner;
            Flow.story = Story;
            Flow.scriptId = "flow-test";
            Flow.slotIds = new[] { "slot-0" };
            Flow.titleScreen = Title;
            Flow.gameplayUi = Gameplay;
            Flow.storyLayer = StoryLayer;
            Flow.chrome = Chrome;
            Flow.hideUiButton = Button(Chrome.transform);
            Flow.revealArea = Reveal;
            Flow.history = History;
            Flow.readingKeyboard = Keyboard;
            Flow.autoSave = autoSave;
            Flow.quickSave = QuickSave;
            Flow.menuPanel = Menu;
            Flow.saveLoadPanel = SaveLoad;
            Flow.saveLoadView = saveLoadView;
            Flow.settingsView = Settings.gameObject.AddComponent<SettingsView>();
            Flow.settingsPanel = Settings;
            Flow.panels = new[] { Menu, SaveLoad, Settings, Extra };
            Flow.openers = new[]
            {
                new NovelFlow.PanelOpener { button = ExtraOpener, panel = Extra },
                new NovelFlow.PanelOpener { button = Button(Title.transform), panel = Settings },
            };
            Flow.newGameButton = Button(Title.transform);
            Flow.continueButton = ContinueButton;
            Flow.loadGameButton = LoadGameButton;
            Flow.exitButton = Button(Title.transform);
            Flow.menuButton = Button(Chrome.transform);
            Flow.menuSaveButton = Button(Menu.transform);
            Flow.menuLoadButton = Button(Menu.transform);
            Flow.menuTitleButton = Button(Menu.transform);
            Flow.QuitAction = () => QuitCount++;

            // Before the storage: binding the panels reads the runner's settings and languages.
            beforeStart?.Invoke(this);
            Flow.Storage = Saves;
            root.SetActive(true);
        }

        public void Dispose()
        {
            Time.timeScale = 1f;
            foreach (Object obj in _spawned)
            {
                if (obj != null)
                    UnityEngine.Object.Destroy(obj);
            }
        }

        // Turns lines until the story waits on its options, or until it ends.
        public IEnumerator AdvanceToChoice()
        {
            for (int i = 0; i < 300 && !Options[0].gameObject.activeSelf && Runner.IsRunning; i++)
            {
                Advance.Pending = true;
                yield return null;
            }
        }

        public IEnumerator AdvanceToEnd()
        {
            for (int i = 0; i < 300 && Runner.IsRunning; i++)
            {
                Advance.Pending = true;
                yield return null;
            }
        }

        public T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

        public GameObject Object() => Track(new GameObject("Flow part"));

        public NovelPanel Panel()
        {
            GameObject go = Object();
            go.SetActive(false);
            var panel = go.AddComponent<NovelPanel>();
            panel.closeButton = Button(go.transform);
            return panel;
        }

        public Button Button(Transform parent, bool hidden = false)
        {
            GameObject go = Object();
            go.transform.SetParent(parent);
            var button = go.AddComponent<Button>();
            GameObject label = Object();
            label.transform.SetParent(go.transform);
            label.AddComponent<TextMeshProUGUI>();
            if (hidden)
                go.SetActive(false);
            return button;
        }
    }
}
