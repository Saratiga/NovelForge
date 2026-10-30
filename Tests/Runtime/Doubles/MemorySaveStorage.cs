using System.Collections.Generic;
using Newtonsoft.Json;

namespace NovelForge.Runtime.Tests
{
    // Slots kept as JSON in memory, so a loaded save never shares objects with the one that was saved.
    public class MemorySaveStorage : ISaveStorage
    {
        public readonly Dictionary<string, string> Slots = new();
        public bool FailSaves;
        public int SaveCount;

        public bool Save(string slotId, SaveData data)
        {
            SaveCount++;
            if (FailSaves)
                return false;
            data.SchemaVersion = JsonSaveStorage.CurrentSchemaVersion;
            Slots[slotId] = JsonConvert.SerializeObject(data);
            return true;
        }

        // Like JsonSaveStorage: a slot that does not parse is Incompatible, without data.
        public SaveLoadResult Load(string slotId)
        {
            if (!Slots.TryGetValue(slotId, out string json))
                return new SaveLoadResult { Status = SaveLoadStatus.NotFound };
            try
            {
                return new SaveLoadResult { Status = SaveLoadStatus.Success, Data = JsonConvert.DeserializeObject<SaveData>(json) };
            }
            catch (JsonException)
            {
                return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = -1 };
            }
        }

        public bool SlotExists(string slotId) => Slots.ContainsKey(slotId);

        public void Put(string slotId, SaveData data) => Slots[slotId] = JsonConvert.SerializeObject(data);
    }
}
