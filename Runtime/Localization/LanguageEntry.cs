using System;
using UnityEngine;

namespace NovelForge.Runtime
{
    // One translation of a novel: a flat JSON file of line ids and reserved keys.
    [Serializable]
    public class LanguageEntry
    {
        public string code;
        // In that language: "Русский". The settings panel shows it.
        public string name;
        public TextAsset file;
        // This language's voice clips; null means the language has no voice (silence, not the
        // source language's voice).
        public AudioLibrary voiceLibrary;
    }

    public readonly struct LanguageOption
    {
        public LanguageOption(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public string Code { get; }
        public string Name { get; }
    }
}
