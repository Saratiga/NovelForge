using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class JsonSaveStorage : ISaveStorage
    {
        public const int CurrentSchemaVersion = 2;

        private readonly string _directory;
        // How a file is written; tests swap it to fail midway.
        internal Action<string, string> WriteText = File.WriteAllText;

        public JsonSaveStorage() : this(Application.persistentDataPath)
        {
        }

        internal JsonSaveStorage(string directory)
        {
            _directory = directory;
        }

        public bool Save(string slotId, SaveData data)
        {
            data.SchemaVersion = CurrentSchemaVersion;
            string path = PathFor(slotId);
            string temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(_directory);
                // Written beside the slot and swapped in whole: a write that fails or is killed midway (an autosave
                // on quit, a full disk) leaves the previous save as it was.
                WriteText(temporary, JsonConvert.SerializeObject(data));
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
                return true;
            }
            // An autosave on pause or quit must never throw; the caller learns from the result.
            catch (Exception e)
            {
                Debug.LogError($"NovelForge: could not write save slot '{slotId}' — {e.Message}");
                try
                {
                    if (File.Exists(temporary))
                        File.Delete(temporary);
                }
                catch (Exception)
                {
                    // Only a leftover .tmp file; the slot itself is untouched.
                }
                return false;
            }
        }

        public SaveLoadResult Load(string slotId)
        {
            string path = PathFor(slotId);
            if (!File.Exists(path))
                return new SaveLoadResult { Status = SaveLoadStatus.NotFound };

            SaveData data;
            try
            {
                data = JsonConvert.DeserializeObject<SaveData>(File.ReadAllText(path));
            }
            catch (JsonException e)
            {
                Debug.LogError($"NovelForge: save slot '{slotId}' is corrupt — {e.Message}");
                return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = -1 };
            }

            if (data == null)
            {
                Debug.LogError($"NovelForge: save slot '{slotId}' is empty or malformed.");
                return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = -1 };
            }

            if (data.SchemaVersion != CurrentSchemaVersion)
                return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = data.SchemaVersion };

            return new SaveLoadResult { Status = SaveLoadStatus.Success, Data = data };
        }

        public bool SlotExists(string slotId) => File.Exists(PathFor(slotId));

        private string PathFor(string slotId) => Path.Combine(_directory, $"{slotId}.json");
    }
}
