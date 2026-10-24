using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public interface IReadLogStorage
    {
        IEnumerable<string> Load();
        void Save(IReadOnlyCollection<string> keys);
    }
}
