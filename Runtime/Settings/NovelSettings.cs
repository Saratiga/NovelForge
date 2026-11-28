using System;

namespace NovelForge.Runtime
{
    // What the player chose in the settings screen, kept between launches. Speeds and volumes are 0..1;
    // the 0.5 speed defaults give the dialogue box's own default timings.
    public class NovelSettings
    {
        private readonly ISettingsStorage _storage;
        private readonly SettingsData _data;
        private bool _changed;

        private NovelSettings(ISettingsStorage storage, SettingsData data)
        {
            _storage = storage;
            _data = data;
        }

        public event Action Changed;

        // With nothing stored the game keeps the screen mode it started in: a player who ran it in a window stays there.
        public static NovelSettings Load(ISettingsStorage storage, bool currentFullScreen = true)
        {
            SettingsData stored = storage?.Load();
            var defaults = new SettingsData();
            var data = new SettingsData
            {
                TextSpeed = Clamp(stored?.TextSpeed ?? defaults.TextSpeed, defaults.TextSpeed),
                AutoSpeed = Clamp(stored?.AutoSpeed ?? defaults.AutoSpeed, defaults.AutoSpeed),
                MusicVolume = Clamp(stored?.MusicVolume ?? defaults.MusicVolume, defaults.MusicVolume),
                SfxVolume = Clamp(stored?.SfxVolume ?? defaults.SfxVolume, defaults.SfxVolume),
                VoiceVolume = Clamp(stored?.VoiceVolume ?? defaults.VoiceVolume, defaults.VoiceVolume),
                FullScreen = stored?.FullScreen ?? currentFullScreen,
                SkipUnread = stored?.SkipUnread ?? defaults.SkipUnread,
                Language = stored?.Language,
            };
            return new NovelSettings(storage, data);
        }

        public float TextSpeed
        {
            get => _data.TextSpeed;
            set => SetFloat(ref _data.TextSpeed, value);
        }

        public float AutoSpeed
        {
            get => _data.AutoSpeed;
            set => SetFloat(ref _data.AutoSpeed, value);
        }

        public float MusicVolume
        {
            get => _data.MusicVolume;
            set => SetFloat(ref _data.MusicVolume, value);
        }

        public float SfxVolume
        {
            get => _data.SfxVolume;
            set => SetFloat(ref _data.SfxVolume, value);
        }

        public float VoiceVolume
        {
            get => _data.VoiceVolume;
            set => SetFloat(ref _data.VoiceVolume, value);
        }

        public bool FullScreen
        {
            get => _data.FullScreen;
            set => SetBool(ref _data.FullScreen, value);
        }

        public bool SkipUnread
        {
            get => _data.SkipUnread;
            set => SetBool(ref _data.SkipUnread, value);
        }

        // The code of the language the player picked; null until they pick one.
        public string Language
        {
            get => _data.Language;
            set
            {
                if (_data.Language == value)
                    return;
                _data.Language = value;
                _changed = true;
                Changed?.Invoke();
            }
        }

        // At text speed 1 the line shows whole at once.
        public float SecondsPerCharacter => 0.04f * (1f - TextSpeed);
        public float AutoDelaySeconds => 2f * (1f - AutoSpeed);
        public float AutoSecondsPerCharacter => 0.08f * (1f - AutoSpeed);

        // Writes only what changed since the last save, so closing a settings panel does not touch the disk.
        public void Save()
        {
            if (!_changed)
                return;
            _changed = false;
            _storage?.Save(_data);
        }

        private void SetFloat(ref float field, float value)
        {
            float clamped = Clamp(value, field);
            if (clamped == field)
                return;
            field = clamped;
            _changed = true;
            Changed?.Invoke();
        }

        private void SetBool(ref bool field, bool value)
        {
            if (field == value)
                return;
            field = value;
            _changed = true;
            Changed?.Invoke();
        }

        // NaN (a hand-edited file) keeps the fallback instead of poisoning every timing.
        private static float Clamp(float value, float fallback) =>
            float.IsNaN(value) ? fallback : Math.Clamp(value, 0f, 1f);
    }
}
