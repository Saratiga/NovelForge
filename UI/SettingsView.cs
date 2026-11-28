using System.Collections.Generic;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // A settings panel: text and auto speed, music, sound and voice volume, full screen, skip unread, language. Every control is
    // optional; an unassigned one is simply not there. Changes apply at once (through NovelRunner.Settings) and are
    // written to disk when the panel closes or the application pauses, not on every slider step, and only if something
    // changed. The full screen toggle shows only in desktop builds; it shows the mode the window is in, so a change made
    // outside the panel (Alt+Enter) is what the toggle shows and what gets remembered when the panel opens.
    public class SettingsView : MonoBehaviour
    {
        [SerializeField] internal Slider textSpeed;
        [SerializeField] internal Slider autoSpeed;
        [SerializeField] internal Slider musicVolume;
        [SerializeField] internal Slider sfxVolume;
        [SerializeField] internal Slider voiceVolume;
        [SerializeField] internal Toggle fullScreen;
        [SerializeField] internal Toggle skipUnread;
        [SerializeField] internal GameObject languageRow;
        [SerializeField] internal Button languageButton;
        [SerializeField] internal TMPro.TMP_Text languageName;

        // Tests set it; null means "is this a desktop build".
        internal static bool? IsDesktopOverride;
        // The screen mode as it is now; null in the Editor, where a toggle changes nothing. Tests swap it.
        internal System.Func<bool?> ActualFullScreen = () => Application.isEditor ? null : ScreenModeSetting.IsFullScreen;

        private NovelSettings _settings;
        private bool _wired;
        private NovelLanguages _languages;

        private static bool IsDesktop
        {
            get
            {
                if (IsDesktopOverride.HasValue)
                    return IsDesktopOverride.Value;
#if UNITY_STANDALONE
                return true;
#else
                return false;
#endif
            }
        }

        public void Bind(NovelSettings settings, NovelLanguages languages = null)
        {
            _settings = settings;
            BindLanguages(languages);
            if (fullScreen != null)
                fullScreen.gameObject.SetActive(IsDesktop);
            // Settings are 0..1; a slider left at another range in the scene would write wrong values.
            foreach (Slider slider in new[] { textSpeed, autoSpeed, musicVolume, sfxVolume, voiceVolume })
            {
                if (slider == null)
                    continue;
                slider.wholeNumbers = false;
                slider.minValue = 0f;
                slider.maxValue = 1f;
            }
            Wire();
            ShowValues();
        }

        private void BindLanguages(NovelLanguages languages)
        {
            if (_languages != null)
                _languages.Changed -= ShowLanguage;
            _languages = languages;
            if (_languages != null)
                _languages.Changed += ShowLanguage;
            bool several = _languages != null && _languages.Available.Count > 1;
            if (languageRow != null)
                languageRow.SetActive(several);
            else if (languageButton != null)
                languageButton.gameObject.SetActive(several);
            ShowLanguage();
        }

        private void ShowLanguage()
        {
            if (languageName == null || _languages == null)
                return;
            foreach (LanguageOption option in _languages.Available)
            {
                if (option.Code == _languages.CurrentCode)
                    languageName.text = option.Name;
            }
        }

        // To the next language, wrapping. The pick is what stays; the runner selects from it, a panel alone selects itself.
        private void OnLanguageClicked()
        {
            if (_settings == null || _languages == null || _languages.Available.Count < 2)
                return;
            IReadOnlyList<LanguageOption> available = _languages.Available;
            int current = 0;
            for (int i = 0; i < available.Count; i++)
            {
                if (available[i].Code == _languages.CurrentCode)
                    current = i;
            }
            string next = available[(current + 1) % available.Count].Code;
            _settings.Language = next;
            _languages.Select(next);
        }

        private void OnDestroy()
        {
            if (_languages != null)
                _languages.Changed -= ShowLanguage;
        }

        // Only on opening: at Bind the game has yet to apply the stored mode, and the mode it started in must not replace it.
        internal void OnEnable()
        {
            if (_settings != null && IsDesktop && ActualFullScreen() is bool actual)
                _settings.FullScreen = actual;
            ShowValues();
        }

        internal void OnDisable() => _settings?.Save();

        internal void OnApplicationPause(bool paused)
        {
            if (paused)
                _settings?.Save();
        }

        private void ShowValues()
        {
            if (_settings == null)
                return;
            if (textSpeed != null) textSpeed.SetValueWithoutNotify(_settings.TextSpeed);
            if (autoSpeed != null) autoSpeed.SetValueWithoutNotify(_settings.AutoSpeed);
            if (musicVolume != null) musicVolume.SetValueWithoutNotify(_settings.MusicVolume);
            if (sfxVolume != null) sfxVolume.SetValueWithoutNotify(_settings.SfxVolume);
            if (voiceVolume != null) voiceVolume.SetValueWithoutNotify(_settings.VoiceVolume);
            if (fullScreen != null) fullScreen.SetIsOnWithoutNotify(_settings.FullScreen);
            if (skipUnread != null) skipUnread.SetIsOnWithoutNotify(_settings.SkipUnread);
        }

        private void Wire()
        {
            if (_wired)
                return;
            _wired = true;
            if (textSpeed != null) textSpeed.onValueChanged.AddListener(v => { if (_settings != null) _settings.TextSpeed = v; });
            if (autoSpeed != null) autoSpeed.onValueChanged.AddListener(v => { if (_settings != null) _settings.AutoSpeed = v; });
            if (musicVolume != null) musicVolume.onValueChanged.AddListener(v => { if (_settings != null) _settings.MusicVolume = v; });
            if (sfxVolume != null) sfxVolume.onValueChanged.AddListener(v => { if (_settings != null) _settings.SfxVolume = v; });
            if (voiceVolume != null) voiceVolume.onValueChanged.AddListener(v => { if (_settings != null) _settings.VoiceVolume = v; });
            if (skipUnread != null) skipUnread.onValueChanged.AddListener(v => { if (_settings != null) _settings.SkipUnread = v; });
            if (fullScreen != null) fullScreen.onValueChanged.AddListener(OnFullScreenChanged);
            if (languageButton != null) languageButton.onClick.AddListener(OnLanguageClicked);
        }

        private void OnFullScreenChanged(bool on)
        {
            if (_settings == null)
                return;
            _settings.FullScreen = on;
            ScreenModeSetting.Apply(on);
        }
    }
}
