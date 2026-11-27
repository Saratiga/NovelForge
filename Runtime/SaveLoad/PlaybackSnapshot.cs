using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public struct PlaybackSnapshot
    {
        public int PointerIndex;
        // Return addresses, innermost first; the saved call stack keeps exactly this shape.
        public int[] CallStack;
        // Per-'gosub' state aligned one-to-one with CallStack, innermost first. Null when the
        // snapshot was built from a bare call stack (the editor debugger, or a restore that only
        // moves the pointer): those callers know nothing about scope frames, and leave them alone.
        public CallFrameSnapshot[] CallFrames;
    }

    public struct CallFrameSnapshot
    {
        public int Depth;
        public Dictionary<string, object> Variables;
    }
}
