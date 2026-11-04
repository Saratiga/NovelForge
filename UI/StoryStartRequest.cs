using System.Collections.Generic;
using NovelForge.Runtime;

namespace NovelForge.UI
{
    /// <summary>
    /// A place to start a story from, with its state: what the Story Debugger hands to the next
    /// <see cref="NovelRunner.Prepare"/> in the editor. A null stack, variables or scene means empty.
    /// </summary>
    public sealed class StoryStartRequest
    {
        public NovelScriptAsset Script;
        public ScriptPosition Position;
        public ScriptPosition[] CallStack;
        public Dictionary<string, object> Variables;
        public SceneState Scene;
    }
}
