using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class SettingsViewTests
    {
        private readonly List<GameObject> _spawned = new();
        private MemorySettingsStorage _storage;
        private NovelSettings _settings;

        [SetUp]
        public void SetUp()
        {
            _storage = new MemorySettingsStorage
            {
                Initial = new SettingsData { TextSpeed = 0.25f, AutoSpeed = 0.75f, MusicVolume = 0.5f, SfxVolume = 0.4f, VoiceVolume = 0.35f, FullScreen = false, SkipUnread = true },
            };
            _settings = NovelSettings.Load(_storage);
            SettingsView.IsDesktopOverride = true;
        }

        [TearDown]
        public void TearDown()
        {
            SettingsView.IsDesktopOverride = null;
            foreach (var go in _spawned)
                Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        private T Control<T>(string name) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            _spawned.Add(go);
            return go.AddComponent<T>();
        }

        private NovelLanguages ThreeLanguages() => new("en", "English", new[]
        {
            new LanguageEntry { code = "ru", name = "Русский" },
            new LanguageEntry { code = "de", name = "Deutsch" },
        });

        private SettingsView ViewWithLanguageButton(out GameObject row)
        {
            row = new GameObject("LanguageRow");
            _spawned.Add(row);
            var go = new GameObject("Settings");
            _spawned.Add(go);
            var view = go.AddComponent<SettingsView>();
            view.languageRow = row;
            view.languageButton = Control<Button>("LanguageButton");
            view.languageName = Control<TMPro.TextMeshProUGUI>("LanguageName");
            return view;
        }

        [Test]
        public void LanguageButton_ShowsTheNameAndMovesOn_Wrapping()
        {
            SettingsView view = ViewWithLanguageButton(out GameObject row);
            NovelLanguages languages = ThreeLanguages();
            view.Bind(_settings, languages);
            Assert.That(view.languageName.text, Is.EqualTo("English"));
            Assert.That(row.activeSelf, Is.True);

            view.languageButton.onClick.Invoke();
            Assert.That(view.languageName.text, Is.EqualTo("Русский"));
            Assert.That(_settings.Language, Is.EqualTo("ru"));
            Assert.That(languages.CurrentCode, Is.EqualTo("ru"));

            view.languageButton.onClick.Invoke();
            view.languageButton.onClick.Invoke();
            Assert.That(view.languageName.text, Is.EqualTo("English"));
            Assert.That(_settings.Language, Is.EqualTo("en"));
        }

        [Test]
        public void LanguageButton_ShowsAChangeMadeElsewhere()
        {
            SettingsView view = ViewWithLanguageButton(out _);
            NovelLanguages languages = ThreeLanguages();
            view.Bind(_settings, languages);

            languages.Select("de");

            Assert.That(view.languageName.text, Is.EqualTo("Deutsch"));
        }

        [Test]
        public void LanguageRow_OneLanguage_Hides()
        {
            SettingsView view = ViewWithLanguageButton(out GameObject row);

            view.Bind(_settings, new NovelLanguages("en", "English", new LanguageEntry[0]));

            Assert.That(row.activeSelf, Is.False);
        }

        [Test]
        public void LanguageRow_NoLanguages_Hides()
        {
            SettingsView view = ViewWithLanguageButton(out GameObject row);

            view.Bind(_settings);

            Assert.That(row.activeSelf, Is.False);
        }

        private SettingsView FullView()
        {
            var go = new GameObject("Settings");
            _spawned.Add(go);
            var view = go.AddComponent<SettingsView>();
            view.textSpeed = Control<Slider>("TextSpeed");
            view.autoSpeed = Control<Slider>("AutoSpeed");
            view.musicVolume = Control<Slider>("Music");
            view.sfxVolume = Control<Slider>("Sfx");
            view.voiceVolume = Control<Slider>("Voice");
            view.fullScreen = Control<Toggle>("FullScreen");
            view.skipUnread = Control<Toggle>("SkipUnread");
            return view;
        }

        [Test]
        public void Bind_ShowsCurrentValues()
        {
            SettingsView view = FullView();

            view.Bind(_settings);

            Assert.That(view.textSpeed.value, Is.EqualTo(0.25f));
            Assert.That(view.autoSpeed.value, Is.EqualTo(0.75f));
            Assert.That(view.musicVolume.value, Is.EqualTo(0.5f));
            Assert.That(view.sfxVolume.value, Is.EqualTo(0.4f));
            Assert.That(view.voiceVolume.value, Is.EqualTo(0.35f));
            Assert.That(view.fullScreen.isOn, Is.False);
            Assert.That(view.skipUnread.isOn, Is.True);
        }

        [Test]
        public void Bind_DoesNotWriteSettings()
        {
            SettingsView view = FullView();
            int changes = 0;
            _settings.Changed += () => changes++;

            view.Bind(_settings);

            Assert.That(changes, Is.EqualTo(0));
        }

        [Test]
        public void Bind_SetsSliderRangeToZeroOne()
        {
            SettingsView view = FullView();
            view.musicVolume.minValue = 0f;
            view.musicVolume.maxValue = 100f;
            view.musicVolume.wholeNumbers = true;

            view.Bind(_settings);

            Assert.That(view.musicVolume.minValue, Is.EqualTo(0f));
            Assert.That(view.musicVolume.maxValue, Is.EqualTo(1f));
            Assert.That(view.musicVolume.wholeNumbers, Is.False);
            Assert.That(view.musicVolume.value, Is.EqualTo(0.5f));
        }

        [Test]
        public void SliderChange_WritesSetting()
        {
            SettingsView view = FullView();
            view.Bind(_settings);

            view.textSpeed.value = 0.9f;
            view.autoSpeed.value = 0.1f;
            view.musicVolume.value = 0.2f;
            view.sfxVolume.value = 0.3f;

            Assert.That(_settings.TextSpeed, Is.EqualTo(0.9f));
            Assert.That(_settings.AutoSpeed, Is.EqualTo(0.1f));
            Assert.That(_settings.MusicVolume, Is.EqualTo(0.2f));
            Assert.That(_settings.SfxVolume, Is.EqualTo(0.3f));
        }

        [Test]
        public void VoiceVolumeSlider_WritesSettingAndShowsChangesElsewhere()
        {
            var go = new GameObject("Settings");
            _spawned.Add(go);
            var view = go.AddComponent<SettingsView>();
            view.voiceVolume = Control<Slider>("Voice");
            view.Bind(_settings);
            Assert.That(view.voiceVolume.value, Is.EqualTo(0.35f));

            view.voiceVolume.value = 0.6f;
            Assert.That(_settings.VoiceVolume, Is.EqualTo(0.6f));

            _settings.VoiceVolume = 0.8f;
            view.OnEnable();

            Assert.That(view.voiceVolume.value, Is.EqualTo(0.8f));
        }

        [Test]
        public void ToggleChange_WritesSetting()
        {
            SettingsView view = FullView();
            view.Bind(_settings);

            view.fullScreen.isOn = true;
            view.skipUnread.isOn = false;

            Assert.That(_settings.FullScreen, Is.True);
            Assert.That(_settings.SkipUnread, Is.False);
        }

        [Test]
        public void SettingsChangedElsewhere_ShownOnEnable()
        {
            SettingsView view = FullView();
            view.Bind(_settings);
            _settings.MusicVolume = 0.8f;

            view.OnEnable();

            Assert.That(view.musicVolume.value, Is.EqualTo(0.8f));
        }

        [Test]
        public void Disable_SavesOnce()
        {
            SettingsView view = FullView();
            view.Bind(_settings);

            view.musicVolume.value = 0.1f;
            view.musicVolume.value = 0.2f;
            Assert.That(_storage.Saves, Is.Empty);

            view.OnDisable();

            Assert.That(_storage.Saves, Has.Count.EqualTo(1));
            Assert.That(_storage.Saves[0].MusicVolume, Is.EqualTo(0.2f));
        }

        [Test]
        public void Pause_Saves()
        {
            SettingsView view = FullView();
            view.Bind(_settings);
            view.musicVolume.value = 0.1f;

            view.OnApplicationPause(true);

            Assert.That(_storage.Saves, Has.Count.EqualTo(1));
        }

        [Test]
        public void MissingFields_NoErrors()
        {
            var go = new GameObject("Settings");
            _spawned.Add(go);
            var view = go.AddComponent<SettingsView>();
            view.musicVolume = Control<Slider>("Music");

            view.Bind(_settings);
            view.musicVolume.value = 0.6f;
            view.OnDisable();

            Assert.That(_settings.MusicVolume, Is.EqualTo(0.6f));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Unbound_NoErrors()
        {
            SettingsView view = FullView();

            Assert.DoesNotThrow(() => view.OnEnable());
            Assert.DoesNotThrow(() => view.OnDisable());
            view.musicVolume.value = 0.3f;
        }

        [Test]
        public void FullScreenToggle_HiddenOffDesktop()
        {
            SettingsView.IsDesktopOverride = false;
            SettingsView view = FullView();

            view.Bind(_settings);

            Assert.That(view.fullScreen.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void FullScreenToggle_ShownOnDesktop()
        {
            SettingsView view = FullView();
            view.fullScreen.gameObject.SetActive(false);

            view.Bind(_settings);

            Assert.That(view.fullScreen.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void ClosingThePanelWithoutAChange_WritesNothing()
        {
            SettingsView view = FullView();
            view.Bind(_settings);

            view.OnDisable();

            Assert.That(_storage.Saves, Is.Empty);
        }

        [Test]
        public void SavingAgainWithoutAChange_WritesNothing()
        {
            SettingsView view = FullView();
            view.Bind(_settings);
            view.musicVolume.value = 0.1f;
            view.OnDisable();

            view.OnDisable();

            Assert.That(_storage.Saves, Has.Count.EqualTo(1));
        }

        [Test]
        public void OpeningThePanel_ShowsTheActualScreenModeAndRemembersIt()
        {
            _settings.FullScreen = true;
            SettingsView view = FullView();
            view.ActualFullScreen = () => false;
            view.Bind(_settings);

            view.OnEnable();

            Assert.That(view.fullScreen.isOn, Is.False);
            Assert.That(_settings.FullScreen, Is.False);
        }

        // A game binds at startup and then applies the stored mode; the mode the game happened to start in must not replace it.
        [Test]
        public void Binding_LeavesTheStoredScreenMode()
        {
            _settings.FullScreen = false;
            SettingsView view = FullView();
            view.ActualFullScreen = () => true;

            view.Bind(_settings);

            Assert.That(_settings.FullScreen, Is.False);
            Assert.That(view.fullScreen.isOn, Is.False);
        }

        [Test]
        public void WithTheScreenModeUnknown_ThePanelShowsTheSetting()
        {
            _settings.FullScreen = true;
            SettingsView view = FullView();
            view.ActualFullScreen = () => null;
            view.Bind(_settings);

            view.OnEnable();

            Assert.That(view.fullScreen.isOn, Is.True);
        }

        [Test]
        public void AwayFromTheDesktop_TheScreenModeIsLeftAlone()
        {
            SettingsView.IsDesktopOverride = false;
            _settings.FullScreen = true;
            SettingsView view = FullView();
            view.ActualFullScreen = () => false;
            view.Bind(_settings);

            view.OnEnable();

            Assert.That(_settings.FullScreen, Is.True);
        }
    }
}
