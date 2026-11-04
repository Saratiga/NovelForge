using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NovelForge.Runtime
{
    // Player settings as JSON in settings.json.
    public class JsonSettingsStorage : ISettingsStorage
    {
        public const string FileName = "settings.json";

        private readonly string _directory;
        private bool _writeErrorLogged;

        public JsonSettingsStorage() : this(Application.persistentDataPath)
        {
        }

        internal JsonSettingsStorage(string directory)
        {
            _directory = directory;
        }

        private string FilePath => _directory + Path.DirectorySeparatorChar + FileName;

        public SettingsData Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return null;
                // Parsed first, so a file that is not JSON fails as a whole while one bad value costs only its own key.
                JObject stored = JObject.Parse(File.ReadAllText(FilePath));
                var badKeys = new List<string>();
                SettingsData data = stored.ToObject<SettingsData>(JsonSerializer.Create(new JsonSerializerSettings
                {
                    Error = (_, e) =>
                    {
                        if (!badKeys.Contains(e.ErrorContext.Path))
                            badKeys.Add(e.ErrorContext.Path);
                        e.ErrorContext.Handled = true;
                    },
                }));
                if (badKeys.Count > 0)
                    Debug.LogWarning($"NovelForge: using defaults for {string.Join(", ", badKeys)} in '{FilePath}'.");
                return data;
            }
            // Any failure at this file boundary only costs the settings, which fall back to their defaults.
            catch (Exception e)
            {
                Debug.LogWarning($"NovelForge: could not read '{FilePath}', using default settings — {e.Message}");
                return null;
            }
        }

        public void Save(SettingsData data)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                AtomicFile.Write(FilePath, JsonConvert.SerializeObject(data));
            }
            catch (Exception e)
            {
                if (_writeErrorLogged)
                    return;
                _writeErrorLogged = true;
                Debug.LogError($"NovelForge: could not write '{FilePath}' — {e.Message}");
            }
        }
    }
}
