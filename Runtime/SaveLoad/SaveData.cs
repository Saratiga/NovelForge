using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public class SaveData
    {
        public int SchemaVersion;
        public string ScriptId;
        public ScriptPosition Position;
        // Since v3 the call stack is one frame per active 'gosub' call, innermost first (the same
        // order as the old ScriptPosition[]), so each call's parameters and 'local' names come back
        // with it.
        public List<CallFrameSave> CallStack;
        public Dictionary<string, object> Variables;
        public SceneState Scene;
        // Optional: saves written before reading history existed have none and load with an empty history.
        public List<HistoryEntry> History;
        // Optional: the ending of a story saved after 'end'.
        public string Ending;
        // Optional, since 0.4.0; saves made before have none and load without a date, a picture or a script check.
        public DateTime? SavedAtUtc;
        // NovelScript.SegmentHash of Position and of each CallStack entry, to tell a save made before a script edit.
        public string PositionHash;
        public string[] CallStackHashes;
        // A JPEG of the stage.
        public byte[] Thumbnail;
    }

    // One active 'gosub' call a save has to bring back: where it resumes, the parameters/locals of
    // its scope frame, and the caller's scope depth from StoryContext.GosubFrameDepths that
    // 'return' restores (a zero-parameter call has empty locals and pushed no frame).
    public class CallFrameSave
    {
        public ScriptPosition Position;
        public Dictionary<string, object> Variables;
        public int Depth;
    }
}
