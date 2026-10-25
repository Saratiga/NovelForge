namespace NovelForge.Runtime
{
    public enum SaveLoadStatus
    {
        Success,
        NotFound,
        Incompatible,
        ScriptMismatch,
        // The script was edited where the saved position depends on it; LoadInto with ignoreScriptChanges loads anyway.
        ScriptChanged,
    }
}
