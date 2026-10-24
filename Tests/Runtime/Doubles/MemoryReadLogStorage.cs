using System.Collections.Generic;
using System.Linq;

namespace NovelForge.Runtime.Tests
{
    public class MemoryReadLogStorage : IReadLogStorage
    {
        public string[] Initial = new string[0];
        public readonly List<string[]> Saves = new();

        public IEnumerable<string> Load() => Initial;

        public void Save(IReadOnlyCollection<string> keys) => Saves.Add(keys.ToArray());
    }
}
