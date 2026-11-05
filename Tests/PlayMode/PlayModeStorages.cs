using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.UI;

namespace NovelForge.PlayMode.Tests
{
    // Keeps a runner under test away from the player's real files.
    internal static class PlayModeStorages
    {
        public static void UseMemory(NovelRunner runner)
        {
            runner.ReadLogStorage = new NoReadLog();
            runner.SettingsStorage = new NoSettings();
            runner.ProgressStorage = new NoProgress();
        }

        // Remembers between runners, for a test of what survives a restart.
        internal class MemorySettings : ISettingsStorage
        {
            public SettingsData Stored;

            public SettingsData Load() => Stored;

            public void Save(SettingsData data) => Stored = data;
        }

        private class NoReadLog : IReadLogStorage
        {
            public IEnumerable<string> Load() => new string[0];
            public void Save(IReadOnlyCollection<string> keys) { }
        }

        private class NoSettings : ISettingsStorage
        {
            public SettingsData Load() => null;
            public void Save(SettingsData data) { }
        }

        private class NoProgress : IProgressStorage
        {
            public ProgressData Load() => null;
            public void Save(ProgressData data) { }
        }
    }
}
