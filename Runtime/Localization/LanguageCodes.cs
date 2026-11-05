using System;
using UnityEngine;

namespace NovelForge.Runtime
{
    public static class LanguageCodes
    {
        // Two letters; null for a language Unity cannot name.
        public static string FromSystem(SystemLanguage language) => language switch
        {
            SystemLanguage.Afrikaans => "af",
            SystemLanguage.Arabic => "ar",
            SystemLanguage.Basque => "eu",
            SystemLanguage.Belarusian => "be",
            SystemLanguage.Bulgarian => "bg",
            SystemLanguage.Catalan => "ca",
            SystemLanguage.Chinese => "zh",
            SystemLanguage.ChineseSimplified => "zh",
            SystemLanguage.ChineseTraditional => "zh",
            SystemLanguage.Czech => "cs",
            SystemLanguage.Danish => "da",
            SystemLanguage.Dutch => "nl",
            SystemLanguage.English => "en",
            SystemLanguage.Estonian => "et",
            SystemLanguage.Faroese => "fo",
            SystemLanguage.Finnish => "fi",
            SystemLanguage.French => "fr",
            SystemLanguage.German => "de",
            SystemLanguage.Greek => "el",
            SystemLanguage.Hebrew => "he",
            SystemLanguage.Hungarian => "hu",
            SystemLanguage.Icelandic => "is",
            SystemLanguage.Indonesian => "id",
            SystemLanguage.Italian => "it",
            SystemLanguage.Japanese => "ja",
            SystemLanguage.Korean => "ko",
            SystemLanguage.Latvian => "lv",
            SystemLanguage.Lithuanian => "lt",
            SystemLanguage.Norwegian => "no",
            SystemLanguage.Polish => "pl",
            SystemLanguage.Portuguese => "pt",
            SystemLanguage.Romanian => "ro",
            SystemLanguage.Russian => "ru",
            SystemLanguage.SerboCroatian => "sr",
            SystemLanguage.Slovak => "sk",
            SystemLanguage.Slovenian => "sl",
            SystemLanguage.Spanish => "es",
            SystemLanguage.Swedish => "sv",
            SystemLanguage.Thai => "th",
            SystemLanguage.Turkish => "tr",
            SystemLanguage.Ukrainian => "uk",
            SystemLanguage.Vietnamese => "vi",
            _ => null,
        };

        // Without regard to case, on the part before '-': "pt-BR" is the same language as "PT".
        public static bool Same(string a, string b) =>
            a != null && b != null && string.Equals(LanguagePart(a), LanguagePart(b), StringComparison.OrdinalIgnoreCase);

        private static string LanguagePart(string code)
        {
            int dash = code.IndexOf('-');
            return dash < 0 ? code : code.Substring(0, dash);
        }
    }
}
