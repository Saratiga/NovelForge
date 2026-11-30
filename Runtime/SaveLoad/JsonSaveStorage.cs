using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class JsonSaveStorage : ISaveStorage
    {
        public const int CurrentSchemaVersion = 4;

        // The value model is double/bool/string/null plus List<object> and Dictionary<string,object>;
        // without the converter Newtonsoft reads them back as JArray/JObject/long.
        private static readonly JsonSerializerSettings SerializerSettings = new JsonSerializerSettings
        {
            Converters = { new ScriptValueConverter() },
        };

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
                AtomicFile.Write(PathFor(slotId), JsonConvert.SerializeObject(data, SerializerSettings), WriteText, ReplaceFile);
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
                JToken token = JsonConvert.DeserializeObject<JToken>(File.ReadAllText(path));
                if (!(token is JObject root))
                    return Malformed(slotId);

                // A hand-edited or corrupt save may store a non-integer (2.5) or a string;
                // JToken.Value<int?> would then throw FormatException/InvalidCastException, which
                // neither catch filter below covers, and take down the title screen.
                if (root["SchemaVersion"] is not JValue { Type: JTokenType.Integer })
                    return Malformed(slotId);

                int schemaVersion = root.Value<int?>("SchemaVersion") ?? 0;
                if (schemaVersion == 2)
                {
                    MigrateFromV2(root);
                    schemaVersion = 3;
                }
                if (schemaVersion == 3)
                {
                    MigrateFromV3(root);
                    schemaVersion = CurrentSchemaVersion;
                }
                if (schemaVersion != CurrentSchemaVersion)
                    return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = schemaVersion };

                data = root.ToObject<SaveData>(JsonSerializer.Create(SerializerSettings));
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
                return Malformed(slotId);

            return new SaveLoadResult { Status = SaveLoadStatus.Success, Data = data };
        }

        public bool SlotExists(string slotId) => File.Exists(PathFor(slotId));

        private SaveLoadResult Malformed(string slotId)
        {
            Debug.LogError($"NovelForge: save slot '{slotId}' is empty or malformed.");
            return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = -1 };
        }

        // v2 stored the call stack as a flat ScriptPosition[] and had no local scopes. Each position
        // becomes a frame with empty locals, numbered from the outermost call inwards so a migrated
        // save still has a depth for every entry; its numbers are normalized to double when the
        // rewritten token is deserialized through ScriptValueConverter.
        private static void MigrateFromV2(JObject root)
        {
            var frames = new JArray();
            if (root["CallStack"] is JArray positions)
            {
                for (int i = 0; i < positions.Count; i++)
                {
                    frames.Add(new JObject
                    {
                        ["Position"] = positions[i].DeepClone(),
                        ["Variables"] = new JObject(),
                        ["Depth"] = positions.Count - 1 - i,
                    });
                }
            }
            root["CallStack"] = frames;
            root["SchemaVersion"] = 3;
        }

        // v3 keyed actors by the slot they stood in and stored no transform. v4 keys them by the
        // character id (a character in two slots keeps the later entry) and fills the transform
        // with the slot's x and the defaults.
        private static void MigrateFromV3(JObject root)
        {
            if (root["Scene"] is JObject scene && scene["Actors"] is JObject actors)
            {
                var moved = new JObject();
                foreach (var property in actors.Properties())
                {
                    if (property.Value is not JObject actor)
                        continue;
                    string characterId = actor.Value<string>("CharacterId");
                    if (string.IsNullOrEmpty(characterId))
                        continue;
                    actor["X"] = ActorPlacement.PresetX(property.Name) ?? ActorPlacement.CenterX;
                    actor["Y"] = 0f;
                    actor["Scale"] = 1f;
                    actor["Z"] = 0;
                    moved[characterId] = actor;
                }
                scene["Actors"] = moved;
            }
            root["SchemaVersion"] = CurrentSchemaVersion;
        }

        private string PathFor(string slotId) => Path.Combine(_directory, $"{slotId}.json");
    }
}
