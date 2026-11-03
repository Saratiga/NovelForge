using System;
using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.UI;

namespace NovelForge.Editor
{
    public enum StoryDebugStatus
    {
        NoRunner,
        NotPrepared,
        WaitingForBegin,
        Running,
        Finished,
    }

    // A place in a script as the author reads it. Line is 0 where there is no command, as at the end of the story.
    public readonly struct StoryPlace
    {
        public StoryPlace(string label, int offset, int line)
        {
            Label = label;
            Offset = offset;
            Line = line;
        }

        public string Label { get; }
        public int Offset { get; }
        public int Line { get; }
    }

    // What a runner's story is doing at this moment, for the Story Debugger.
    public sealed class StoryDebugState
    {
        private StoryDebugState(StoryDebugStatus status) => Status = status;

        public StoryDebugStatus Status { get; }
        public NovelScriptAsset Script { get; private set; }
        public string Ending { get; private set; }
        public StoryPlace Position { get; private set; }
        // Nearest return first.
        public IReadOnlyList<StoryPlace> Stack { get; private set; } = Array.Empty<StoryPlace>();
        public IReadOnlyDictionary<string, object> Variables { get; private set; } = new Dictionary<string, object>();

        public static StoryDebugState Capture(NovelRunner runner)
        {
            if (runner == null)
                return new StoryDebugState(StoryDebugStatus.NoRunner);
            if (runner.Playback == null || runner.Context == null)
                return new StoryDebugState(StoryDebugStatus.NotPrepared);

            PlaybackController playback = runner.Playback;
            NovelScript script = playback.Script;
            PlaybackSnapshot snapshot = playback.CreateSnapshot();
            var stack = new List<StoryPlace>();
            foreach (int index in snapshot.CallStack)
                stack.Add(PlaceOf(script, index));

            StoryDebugStatus status = runner.IsRunning ? StoryDebugStatus.Running
                : playback.IsFinished ? StoryDebugStatus.Finished
                : StoryDebugStatus.WaitingForBegin;
            return new StoryDebugState(status)
            {
                Script = runner.CurrentScript,
                Ending = runner.Ending,
                Position = PlaceOf(script, snapshot.PointerIndex),
                Stack = stack,
                Variables = runner.Context.Variables.Export(),
            };
        }

        private static StoryPlace PlaceOf(NovelScript script, int index)
        {
            ScriptPosition position = script.ToPosition(index);
            return new StoryPlace(position.Label, position.Offset, script.LineOf(index));
        }
    }
}
