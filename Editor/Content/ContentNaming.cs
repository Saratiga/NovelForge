namespace NovelForge.Editor
{
    // File-name conventions that tie art and audio files to the ids the story script uses.
    public static class ContentNaming
    {
        // "<characterId>_<emotion>", split at the first underscore.
        public static bool TryParseCharacterSprite(string fileNameWithoutExtension, out string characterId, out string emotion)
        {
            characterId = null;
            emotion = null;
            int split = fileNameWithoutExtension.IndexOf('_');
            if (split <= 0 || split == fileNameWithoutExtension.Length - 1)
                return false;

            characterId = fileNameWithoutExtension.Substring(0, split);
            emotion = fileNameWithoutExtension.Substring(split + 1);
            return true;
        }
    }
}
