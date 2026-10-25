using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public class MemoryProgressStorage : IProgressStorage
    {
        public ProgressData Initial;
        public readonly List<ProgressData> Saves = new();

        public ProgressData Load() => Initial;

        public void Save(ProgressData data) => Saves.Add(new ProgressData
        {
            Endings = new List<string>(data.Endings),
            Cgs = new List<string>(data.Cgs),
        });
    }
}
