using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public class PlaybackController
    {
        private readonly NovelScript _script;
        private readonly StoryContext _context;
        private readonly StoryPointer _pointer = new();

        public PlaybackController(NovelScript script, StoryContext context)
        {
            _script = script;
            _context = context;
        }

        public NovelScript Script => _script;
        public int CurrentIndex => _pointer.Current;
        public bool IsFinished => _pointer.Current >= _script.Commands.Count;

        public PlaybackSnapshot CreateSnapshot()
        {
            int[] callStack = _pointer.ExportCallStack();
            return new PlaybackSnapshot
            {
                PointerIndex = _pointer.Current,
                CallStack = callStack,
                CallFrames = BuildCallFrames(callStack.Length),
            };
        }

        public void RestoreSnapshot(PlaybackSnapshot snapshot)
        {
            _pointer.Current = snapshot.PointerIndex;
            _pointer.RestoreCallStack(snapshot.CallStack);
            // A snapshot without frames says nothing about scopes (the editor debugger and a plain
            // pointer move build those), so the running frames are left exactly as they were.
            if (snapshot.CallFrames != null)
                RestoreCallFrames(snapshot.CallFrames);
        }

        // The depth and frame stacks are innermost-first, the same order as the call stack, and a
        // gosub pushes one entry to each; a stack shorter than the call stack (a restore from a
        // bare call stack) contributes no locals and depth 0.
        private CallFrameSnapshot[] BuildCallFrames(int count)
        {
            var frames = new CallFrameSnapshot[count];
            int[] depths = _context.GosubFrameDepths.ToArray();
            Dictionary<string, object>[] locals = _context.GosubFrames.ToArray();
            for (int i = 0; i < count; i++)
            {
                frames[i] = new CallFrameSnapshot
                {
                    Depth = i < depths.Length ? depths[i] : 0,
                    Variables = i < locals.Length && locals[i] != null
                        ? new Dictionary<string, object>(locals[i])
                        : new Dictionary<string, object>(),
                };
            }
            return frames;
        }

        // The saved frames are innermost-first. A 'for' loop's frame is not saved (a save inside a
        // loop restarts it), so a saved Depth can count loop frames that are gone after the load.
        // Anything deeper than the frames that really exist is clamped: 'return' must stop at the
        // caller's live depth, or the gosub's own frame would be left behind.
        private void RestoreCallFrames(CallFrameSnapshot[] saved)
        {
            var frames = new List<Dictionary<string, object>>(saved.Length);
            var depths = new List<int>(saved.Length);             // outermost-first, like the calls
            var locals = new List<Dictionary<string, object>>(saved.Length);
            for (int i = saved.Length - 1; i >= 0; i--)
            {
                int depth = saved[i].Depth;
                depths.Add(depth >= 0 && depth <= frames.Count ? depth : frames.Count);
                Dictionary<string, object> variables = saved[i].Variables;
                bool pushedFrame = variables != null && variables.Count > 0;
                locals.Add(pushedFrame ? new Dictionary<string, object>(variables) : null);
                if (pushedFrame)
                    frames.Add(new Dictionary<string, object>(variables));
            }

            _context.Scopes.RestoreFrames(frames);
            _context.GosubFrameDepths.Clear();
            _context.GosubFrames.Clear();
            // Pushed last-to-first so both stacks end up innermost on top, matching the pointer stack.
            for (int i = depths.Count - 1; i >= 0; i--)
            {
                _context.GosubFrameDepths.Push(depths[i]);
                _context.GosubFrames.Push(locals[i]);
            }
        }

        public IEnumerator RunAll()
        {
            while (!IsFinished)
                yield return StepOnce();
        }

        private IEnumerator StepOnce()
        {
            int before = _pointer.Current;
            Command command = _script.Commands[before];
            _pointer.ResetMoved();
            yield return command.Execute(_context, _pointer);
            if (!_pointer.Moved)
                _pointer.Current = before + 1;
        }
    }
}
