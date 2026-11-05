using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public class MemorySettingsStorage : ISettingsStorage
    {
        public SettingsData Initial;
        public readonly List<SettingsData> Saves = new();

        public SettingsData Load() => Initial;

        public void Save(SettingsData data) => Saves.Add(new SettingsData
        {
            TextSpeed = data.TextSpeed,
            AutoSpeed = data.AutoSpeed,
            MusicVolume = data.MusicVolume,
            SfxVolume = data.SfxVolume,
            FullScreen = data.FullScreen,
            SkipUnread = data.SkipUnread,
            Language = data.Language,
        });
    }
}
