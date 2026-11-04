namespace NovelForge.UI
{
    public enum StoryReloadStatus
    {
        Reloaded,
        NotRunning,
        CompileError,
        PositionLost,
    }

    /// <summary>What <see cref="NovelRunner.Reload"/> did.</summary>
    public readonly struct StoryReloadResult
    {
        public StoryReloadResult(StoryReloadStatus status, string message, int line)
        {
            Status = status;
            Message = message;
            Line = line;
        }

        public StoryReloadStatus Status { get; }
        public string Message { get; }
        // 1-based: the compile error's line or the new position's line; 0 for none.
        public int Line { get; }
    }
}
