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
        DeadEnd,
        Loop,
        UnstampedLine,
        BreakOutsideLoop,
        ContinueOutsideLoop,
        ReturnOutsideFunction,
        UnknownFunction,
        GosubArgumentCount,
    }

    // One problem a script check found, at a 1-based source line (0 when it has none).
    public readonly struct ScriptIssue
    {
        public ScriptIssue(int line, ScriptIssueKind kind, string message)
        {
            Line = line;
            Kind = kind;
            Message = message;
        }

        public int Line { get; }
        public ScriptIssueKind Kind { get; }
        public string Message { get; }

        // Errors break the story for the player; the others are worth a look but it still plays.
        public bool IsError => Kind is ScriptIssueKind.CompileError or ScriptIssueKind.BrokenReference
            or ScriptIssueKind.MissingContent or ScriptIssueKind.DeadEnd or ScriptIssueKind.Loop
            or ScriptIssueKind.BreakOutsideLoop or ScriptIssueKind.ContinueOutsideLoop
            or ScriptIssueKind.ReturnOutsideFunction or ScriptIssueKind.UnknownFunction
            or ScriptIssueKind.GosubArgumentCount;

        public override string ToString() => $"line {Line}: {Message}";
    }
}
