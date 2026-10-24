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
    }
}
