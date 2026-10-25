using System.Collections.Generic;
using Newtonsoft.Json;

namespace NovelForge.Runtime
{
    public interface IProgressStorage
    {
        // Null when nothing is stored yet.
        ProgressData Load();
        void Save(ProgressData data);
    }

    // The stored form of PlayerProgress; either list may be null in a hand-edited file.
    public class ProgressData
    {
        [JsonProperty("endings")] public List<string> Endings = new();
        [JsonProperty("cgs")] public List<string> Cgs = new();
    }
}
