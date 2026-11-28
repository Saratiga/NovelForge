namespace NovelForge.Runtime
{
    public interface ISettingsStorage
    {
        // Null when nothing is stored yet; the settings then start from their defaults.
        SettingsData Load();
        void Save(SettingsData data);
    }

    // The stored form of NovelSettings. Field initializers are the defaults, so a file missing a field keeps it.
    public class SettingsData
    {
        public float TextSpeed = 0.5f;
        public float AutoSpeed = 0.5f;
        public float MusicVolume = 1f;
        public float SfxVolume = 1f;
        public float VoiceVolume = 1f;
        public bool FullScreen = true;
        public bool SkipUnread;
        // The language the player picked; null until they pick one.
        public string Language;
    }
}
