namespace NovelForge.Editor
{
    // File-name conventions that tie art and audio files to the ids the story script uses.
    public static class ContentNaming
    {
        // What is wrong with an id for a script or for Windows; null when nothing is.
        public static string IdProblem(string id)
        {
            foreach (char c in id)
            {
                if (char.IsWhiteSpace(c))
                    return "has a space: a script line cannot name it";
            }
            foreach (char c in id)
            {
                if (char.IsUpper(c))
                    return "has a capital letter: scripts must repeat it exactly, and Windows does not tell it from the lower-case name";
            }
            return null;
        }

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
