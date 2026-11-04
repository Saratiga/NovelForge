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
        // How the written file takes the slot's place; tests swap it to act like a platform without File.Replace.
        internal Action<string, string> ReplaceFile = (temporary, path) => File.Replace(temporary, path, null);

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
            try
            {
                Directory.CreateDirectory(_directory);
                AtomicFile.Write(PathFor(slotId), JsonConvert.SerializeObject(data), WriteText, ReplaceFile);
                return true;
            }
            // An autosave on pause or quit must never throw; the caller learns from the result.
            catch (Exception e)
            {
                Debug.LogError($"NovelForge: could not write save slot '{slotId}' — {e.Message}");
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
            // The title screen reads every slot; a file another program holds must not take the screen down.
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogError($"NovelForge: could not read save slot '{slotId}' — {e.Message}");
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
