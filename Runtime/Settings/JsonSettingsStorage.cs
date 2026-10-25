using System;
using System.IO;
using Newtonsoft.Json;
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
                return JsonConvert.DeserializeObject<SettingsData>(File.ReadAllText(FilePath));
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
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(data));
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
