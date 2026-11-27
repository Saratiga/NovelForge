namespace NovelForge.Runtime
{
    // One line of text and the localization id the compiler gave it. Line is 1-based: the option's own line for a
    // choice option. The stamping tool and the UnstampedLine check read these.
    internal readonly struct LineIdEntry
    {
        public LineIdEntry(int line, string id, bool isExplicit, string text = null, string file = null)
        {
            Text = text;
            Line = line;
            Id = id;
            IsExplicit = isExplicit;
            File = file;
        }

        public int Line { get; }
        public string Id { get; }
        public bool IsExplicit { get; }
        // What the script shows, without tags.
        public string Text { get; }
        // The file the line belongs to: the entry path or an include's path for a merged script, null
        // for a bare source string. Line stays the line within that file.
        public string File { get; }

        public override string ToString() => $"{Line}:{Id}{(IsExplicit ? " (explicit)" : "")}";
    }
}
