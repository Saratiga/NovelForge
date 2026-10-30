using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public class SaveData
    {
        public int SchemaVersion;
        public string ScriptId;
        public ScriptPosition Position;
        public ScriptPosition[] CallStack;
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
}
