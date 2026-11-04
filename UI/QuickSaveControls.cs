using System;
using NovelForge.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // Quick save and quick load: two optional buttons and F5/F9 on desktop. Saving flashes a "Saved" text for a moment
    // of unscaled time, so it shows while the game is paused too. Loading restores the quick slot at once and goes on
    // playing; a slot that cannot be loaded (for example after a script edit) leaves the run alone and raises
    // LoadFailed, so the game can open its load screen. Disable the component while the story is not on screen.
    public class QuickSaveControls : MonoBehaviour
    {
        [SerializeField] internal Button quickSaveButton;
        [SerializeField] internal Button quickLoadButton;
        [SerializeField] internal TMP_Text savedText;
        [SerializeField] internal float savedSeconds = 1f;
        [SerializeField] internal string slotId = "quick";
        [SerializeField] internal bool keyboard = true;

        internal Func<bool> SaveKeyDown = DefaultSaveKeyDown;
        internal Func<bool> LoadKeyDown = DefaultLoadKeyDown;
        internal Func<float> UnscaledTime = () => Time.unscaledTime;

        private NovelSaves _saves;
        private NovelRunner _runner;
        private bool _wired;
        private float _hideSavedAt = -1f;

        public event Action Loaded;
        public event Action<SaveLoadResult> LoadFailed;

        public void Bind(NovelSaves saves, NovelRunner runner)
        {
            if (_saves != null)
                _saves.Saved -= RefreshLoadButton;
            _saves = saves;
            _runner = runner;
            if (_saves != null)
                _saves.Saved += RefreshLoadButton;
            Wire();
            HideSavedText();
            RefreshLoadButton();
        }

        public void QuickSave()
        {
            // The key may come before any story has started: there is nothing to save yet.
            if (_runner == null || _runner.Playback == null)
                return;
            if (_saves == null || !_saves.Save(slotId))
                return;
            if (savedText != null)
            {
                savedText.gameObject.SetActive(true);
                _hideSavedAt = UnscaledTime() + savedSeconds;
            }
        }

        public void QuickLoad()
        {
            if (_saves == null || _runner == null || !_saves.SlotExists(slotId))
                return;
            SaveLoadResult result = _saves.Load(slotId);
            if (result.Status != SaveLoadStatus.Success)
            {
                Debug.LogWarning($"NovelForge: quick load from slot '{slotId}' did not load — {result.Status}.");
                LoadFailed?.Invoke(result);
                return;
            }
            _runner.Begin();
            Loaded?.Invoke();
        }

        private void OnEnable() => RefreshLoadButton();

        internal void OnDisable() => HideSavedText();

        private void OnDestroy()
        {
            if (_saves != null)
                _saves.Saved -= RefreshLoadButton;
        }

        private void Update() => Tick();

        internal void Tick()
        {
            if (keyboard)
            {
                if (SaveKeyDown())
                    QuickSave();
                else if (LoadKeyDown())
                    QuickLoad();
            }
            if (_hideSavedAt >= 0f && UnscaledTime() >= _hideSavedAt)
                HideSavedText();
        }

        private void Wire()
        {
            if (_wired)
                return;
            _wired = true;
            if (quickSaveButton != null)
                quickSaveButton.onClick.AddListener(QuickSave);
            if (quickLoadButton != null)
                quickLoadButton.onClick.AddListener(QuickLoad);
        }

        private void HideSavedText()
        {
            _hideSavedAt = -1f;
            if (savedText != null)
                savedText.gameObject.SetActive(false);
        }

        private void RefreshLoadButton()
        {
            if (quickLoadButton != null)
                quickLoadButton.interactable = _saves != null && _saves.SlotExists(slotId);
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private static bool DefaultSaveKeyDown() => Input.GetKeyDown(KeyCode.F5);
        private static bool DefaultLoadKeyDown() => Input.GetKeyDown(KeyCode.F9);
#else
        private static bool DefaultSaveKeyDown() => false;
        private static bool DefaultLoadKeyDown() => false;
#endif
    }
}
