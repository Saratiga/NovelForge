namespace NovelForge.Editor
{
    public enum ScriptIssueKind
    {
        CompileError,
        BrokenReference,
        UnreachableLabel,
        ReadNeverSet,
        SetNeverRead,
        LongLine,
        LongChoice,
        MissingContent,
        UnvoicedLine,
        DeadEnd,
        Loop,
        UnstampedLine,
        BreakOutsideLoop,
        ContinueOutsideLoop,
        ReturnOutsideFunction,
        UnknownFunction,
        GosubArgumentCount,
        // A transform tag puts an actor beyond the visible width (x outside 0..1). Legal — walking
        // off stage needs it — but worth a note.
        OffStage,
        // Text effect markers: an open without its close (or a close with no open), an effect
        // opened inside another, and a name this build cannot animate. All notes, not errors.
        UnbalancedTextEffect,
        NestedTextEffect,
        UnknownTextEffect,
    }

    // One problem a script check found, at a 1-based source line (0 when it has none).
    public readonly struct ScriptIssue
    {
        public ScriptIssue(int line, ScriptIssueKind kind, string message)
            : this(line, kind, message, null)
        {
        }

        public ScriptIssue(int line, ScriptIssueKind kind, string message, string file)
        {
            Line = line;
            Kind = kind;
            Message = message;
            File = file;
        }

        public int Line { get; }
        public ScriptIssueKind Kind { get; }
        public string Message { get; }
        // The file the line belongs to; null for a bare source string. With 'include' the commands
        // of one script come from several files, so Line alone would not say which one.
        public string File { get; }

        // Errors break the story for the player; the others are worth a look but it still plays.
        public bool IsError => Kind is ScriptIssueKind.CompileError or ScriptIssueKind.BrokenReference
            or ScriptIssueKind.MissingContent or ScriptIssueKind.DeadEnd or ScriptIssueKind.Loop
            or ScriptIssueKind.BreakOutsideLoop or ScriptIssueKind.ContinueOutsideLoop
            or ScriptIssueKind.ReturnOutsideFunction or ScriptIssueKind.UnknownFunction
            or ScriptIssueKind.GosubArgumentCount;

        public override string ToString() => $"line {Line}: {Message}";
    }
}
