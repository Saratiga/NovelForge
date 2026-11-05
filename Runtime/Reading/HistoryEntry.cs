namespace NovelForge.Runtime
{
    public enum HistoryEntryKind
    {
        Line,
        Choice,
    }

    // One row of the reading history: a shown line (CharacterId null for narration) or a picked choice.
    // Text is already localized. Public fields so saves serialize it as is.
    public class HistoryEntry
    {
        public HistoryEntryKind Kind;
        public string CharacterId;
        public string Text;
        // Optional: an entry from a save made before 0.8.0 has none, and keeps the language it was read in.
        public string LineId;
    }
}
