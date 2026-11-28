using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using UnityEngine;
using Random = System.Random;

namespace NovelForge.Editor
{
    public sealed class WalkResult
    {
        public IReadOnlyCollection<string> Endings;
        public IReadOnlyList<ScriptIssue> Issues;
        public int StatesVisited;
    }

    // How a story reaches a label: the state at the moment the pointer first arrives there.
    public sealed class StoryPath
    {
        public PlaybackSnapshot Snapshot;
        public IReadOnlyDictionary<string, object> Variables;
        public SceneState Scene;
        public int ChoicesTaken;
    }

    public sealed class RunStats
    {
        public int CompletedRuns, TimedOutRuns, FailedRuns, MinWords, AverageWords, MaxWords;
        public IReadOnlyDictionary<string, int> EndingCounts;
    }

    // Plays a compiled story with instant fake presenters to prove every branch reaches an 'end'. Unity logging
    // is off while it runs: commands that log on purpose ('return' with an empty stack) would only repeat what the
    // result already says.
    public static class StoryWalker
    {
        // Explores every reachable (position, call stack, variables) state at each choice. Each state is
        // expanded once, so branches that converge with equal variables are not walked twice. A loop through
        // a choice that changes a variable every lap has no end; past maxStates new choices stop expanding
        // and the walk reports a loop, while already queued branches still run to their ends.
        public static WalkResult Explore(NovelScript script, int maxStepsPerSegment = 100000, int maxStates = 20000)
        {
            var walk = new Walk(script, maxStepsPerSegment, maxStates);
            RunWalk(walk);
            return new WalkResult { Endings = walk.Endings, Issues = walk.Issues, StatesVisited = walk.StatesVisited };
        }

        // The first path the walk finds to a label, in the order Explore goes (first option first). Null when the
        // label does not exist, has no commands, or is not reached within the limits.
        public static StoryPath FindPath(NovelScript script, string label, int maxStepsPerSegment = 100000, int maxStates = 20000)
        {
            if (label == null || !script.Labels.TryGetValue(label, out int start) || start >= script.Commands.Count)
                return null;
            var walk = new Walk(script, maxStepsPerSegment, maxStates, start);
            RunWalk(walk);
            return walk.Found;
        }

        private static void RunWalk(Walk walk)
        {
            bool logging = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;
            try
            {
                walk.RunSegment(null);
                while (walk.Pending.Count > 0 && walk.Found == null)
                    walk.RunSegment(walk.Pending.Pop());
            }
            finally
            {
                Debug.unityLogger.logEnabled = logging;
            }
        }

        public static RunStats RandomRuns(NovelScript script, int runs, int seed, int maxSteps = 1000000)
        {
            var rng = new Random(seed);
            var words = new List<int>();
            var stats = new RunStats();
            var endings = new Dictionary<string, int>();
            bool logging = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;
            try
            {
                for (int i = 0; i < runs; i++)
                {
                    var session = new Session(script, null, null);
                    session.Choices.Policy = count => rng.Next(count);
                    bool finished;
                    try
                    {
                        finished = Drive(session.Controller.RunAll(), maxSteps, () => false);
                    }
                    catch (Exception)
                    {
                        stats.FailedRuns++;
                        continue;
                    }
                    if (!finished)
                    {
                        stats.TimedOutRuns++;
                        continue;
                    }
                    stats.CompletedRuns++;
                    words.Add(session.Dialogue.Words);
                    string ending = session.Context.Ending;
                    if (ending != null)
                        endings[ending] = endings.TryGetValue(ending, out int n) ? n + 1 : 1;
                }
            }
            finally
            {
                Debug.unityLogger.logEnabled = logging;
            }
            if (words.Count > 0)
            {
                stats.MinWords = words.Min();
                stats.MaxWords = words.Max();
                stats.AverageWords = (int)Math.Round(words.Average());
            }
            stats.EndingCounts = endings;
            return stats;
        }

        private sealed class Walk
        {
            public readonly HashSet<string> Endings = new();
            public readonly List<ScriptIssue> Issues = new();
            public readonly Stack<PendingState> Pending = new();
            public int StatesVisited;
            public StoryPath Found;

            private readonly NovelScript _script;
            private readonly int _maxSteps, _maxStates, _target;
            private readonly HashSet<string> _seen = new();
            private bool _capReported;

            public Walk(NovelScript script, int maxSteps, int maxStates, int target = -1)
            {
                _script = script;
                _maxSteps = maxSteps;
                _maxStates = maxStates;
                _target = target;
            }

            public void RunSegment(PendingState state)
            {
                var session = new Session(_script, state?.Snapshot, state?.Variables, state?.Scene,
                    state?.Frames, state?.GosubDepths, state?.LoopStates);
                int answer = state?.Answer ?? -1;
                int choices = state?.Choices ?? 0;
                bool answered = answer < 0;
                session.Choices.Policy = count =>
                {
                    if (!answered)
                    {
                        answered = true;
                        return answer;
                    }
                    // A new choice: record it for expansion and stop this segment here.
                    PlaybackSnapshot at = session.Controller.CreateSnapshot();
                    IReadOnlyDictionary<string, object> vars = session.Context.Variables.Export();
                    // Copied once per choice state: the options of one choice only read it, each into its own session.
                    var sceneAtChoice = new SceneState();
                    sceneAtChoice.CopyFrom(session.Context.Scene);
                    // A choice inside a for loop needs the frame holding the loop variable and the
                    // loop's iteration state; a gosub choice needs its frame depths to return right.
                    IReadOnlyList<Dictionary<string, object>> frames = CopyFrames(session.Context.Scopes.Frames);
                    int[] depths = session.Context.GosubFrameDepths.ToArray();
                    Dictionary<int, ForEachCommand.IterationState> loops = session.CaptureLoopStates();
                    if (StatesVisited >= _maxStates)
                    {
                        if (!_capReported)
                        {
                            _capReported = true;
                            Issues.Add(new ScriptIssue(_script.LineOf(at.PointerIndex), ScriptIssueKind.Loop,
                                $"more than {_maxStates} choice states: a choice loop changes state every lap"));
                        }
                    }
                    else if (_seen.Add(Key(at, vars, frames, loops)))
                    {
                        StatesVisited++;
                        for (int i = count - 1; i >= 0; i--)
                        {
                            Pending.Push(new PendingState
                            {
                                Snapshot = at,
                                Variables = vars,
                                Scene = sceneAtChoice,
                                Frames = frames,
                                GosubDepths = depths,
                                LoopStates = loops,
                                Answer = i,
                                Choices = choices + 1,
                            });
                        }
                    }
                    session.Stopped = true;
                    return 0;
                };

                bool finished;
                try
                {
                    finished = Drive(session.Controller.RunAll(), _maxSteps, () =>
                    {
                        int index = session.Controller.CurrentIndex;
                        if (index >= 0 && index < _script.Commands.Count)
                            session.LastStarted = index;
                        if (index == _target && Found == null)
                        {
                            Found = PathOf(session, choices);
                            session.Stopped = true;
                        }
                        return session.Stopped;
                    });
                }
                catch (Exception e)
                {
                    int index = session.Controller.CurrentIndex;
                    Issues.Add(new ScriptIssue(_script.LineOf(index), ScriptIssueKind.DeadEnd,
                        $"exception: {e.GetType().Name}: {e.Message} (variables {Describe(session.Context.Variables.Export())})"));
                    return;
                }
                if (!finished)
                {
                    Issues.Add(new ScriptIssue(_script.LineOf(session.Controller.CurrentIndex), ScriptIssueKind.Loop,
                        $"no choice or end within {_maxSteps} steps"));
                    return;
                }
                if (session.Stopped)
                    return;
                if (session.Context.Ending != null)
                    Endings.Add(session.Context.Ending);
                else
                    Issues.Add(new ScriptIssue(_script.LineOf(session.LastStarted), ScriptIssueKind.DeadEnd,
                        $"the story finishes without 'end' (variables {Describe(session.Context.Variables.Export())})"));
            }
        }

        // One branch waiting to be played: the pointer, the globals, the scene, and the local state
        // (scope frames, gosub depths, for-loop iteration) that a choice inside a loop depends on.
        private sealed class PendingState
        {
            public PlaybackSnapshot Snapshot;
            public IReadOnlyDictionary<string, object> Variables;
            public SceneState Scene;
            public IReadOnlyList<Dictionary<string, object>> Frames;
            public int[] GosubDepths;
            public Dictionary<int, ForEachCommand.IterationState> LoopStates;
            public int Answer;
            public int Choices;
        }

        private static StoryPath PathOf(Session session, int choices)
        {
            var scene = new SceneState();
            scene.CopyFrom(session.Context.Scene);
            return new StoryPath
            {
                Snapshot = session.Controller.CreateSnapshot(),
                Variables = session.Context.Variables.Export(),
                Scene = scene,
                ChoicesTaken = choices,
            };
        }

        // Steps nested coroutines by hand. False when the step budget runs out.
        private static bool Drive(IEnumerator routine, int maxSteps, Func<bool> stop)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            int steps = 0;
            while (stack.Count > 0)
            {
                if (stop())
                    return true;
                if (++steps > maxSteps)
                    return false;
                IEnumerator top = stack.Peek();
                if (!top.MoveNext())
                    stack.Pop();
                else if (top.Current is IEnumerator nested)
                    stack.Push(nested);
            }
            return true;
        }

        private static string Key(PlaybackSnapshot snapshot, IReadOnlyDictionary<string, object> variables,
            IReadOnlyList<Dictionary<string, object>> frames, Dictionary<int, ForEachCommand.IterationState> loops) =>
            snapshot.PointerIndex + "|" + string.Join(",", snapshot.CallStack ?? Array.Empty<int>())
            + "|" + Describe(variables) + "|" + DescribeFrames(frames) + "|" + DescribeLoops(loops);

        private static string DescribeFrames(IReadOnlyList<Dictionary<string, object>> frames) =>
            frames == null ? string.Empty : string.Join("/", frames.Select(Describe));

        // Two iteration positions of the same loop are different states even when every global and
        // local variable matches (the loop body may have only been walked once so far).
        private static string DescribeLoops(Dictionary<int, ForEachCommand.IterationState> loops) =>
            loops == null
                ? string.Empty
                : string.Join(",", loops.OrderBy(p => p.Key)
                    .Select(p => p.Key + "=" + p.Value.Index + "/" + (p.Value.Items == null ? -1 : p.Value.Items.Count)));

        private static IReadOnlyList<Dictionary<string, object>> CopyFrames(
            IReadOnlyList<Dictionary<string, object>> frames)
        {
            var copy = new List<Dictionary<string, object>>(frames.Count);
            foreach (Dictionary<string, object> frame in frames)
                copy.Add(new Dictionary<string, object>(frame));
            return copy;
        }

        // Type-tagged, culture-invariant and quoted, so 1 and "1", or a string holding ";", never collide.
        private static string Describe(IReadOnlyDictionary<string, object> variables) =>
            string.Join(";", variables.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + Encode(p.Value)));

        private static string Encode(object value) => value switch
        {
            null => "null",
            string text => "s" + text.Length + ":" + text,
            float or double => value.GetType().Name + ":" + ((IFormattable)value).ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            IFormattable number => value.GetType().Name + ":" + number.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => value.GetType().Name + ":" + value,
        };

        private sealed class Session
        {
            public readonly StoryContext Context = new();
            public readonly PlaybackController Controller;
            public readonly CountingDialogue Dialogue = new();
            public readonly PolicyChoices Choices = new();
            public bool Stopped;
            // The last command started, so a story that runs off its end is reported where it stopped.
            public int LastStarted = -1;

            public Session(NovelScript script, PlaybackSnapshot? snapshot, IReadOnlyDictionary<string, object> variables,
                SceneState scene = null, IReadOnlyList<Dictionary<string, object>> frames = null,
                int[] gosubDepths = null, Dictionary<int, ForEachCommand.IterationState> loopStates = null)
            {
                Context.Dialogue = Dialogue;
                Context.Choices = Choices;
                Context.Audio = Instant.Instance;
                Context.Backgrounds = Instant.Instance;
                Context.Timing = Instant.Instance;
                if (variables != null)
                    Context.Variables.Import(variables);
                if (scene != null)
                    Context.Scene.CopyFrom(scene);
                // Every session starts from a clean loop state; a state captured at a choice then
                // overwrites it, so branches expanded from different laps cannot leak into each other.
                ResetLoopStates(script);
                if (frames != null)
                    Context.Scopes.RestoreFrames(frames);
                RestoreGosubDepths(gosubDepths);
                RestoreLoopStates(script, loopStates);
                Controller = new PlaybackController(script, Context);
                if (snapshot.HasValue)
                {
                    // The walker restores frames, gosub depths and loop states itself; RestoreSnapshot
                    // must only move the pointer and call stack, or its frames would overwrite them.
                    var snap = snapshot.Value;
                    snap.CallFrames = null;
                    Controller.RestoreSnapshot(snap);
                }
            }

            public Dictionary<int, ForEachCommand.IterationState> CaptureLoopStates()
            {
                IReadOnlyList<Command> commands = Controller.Script.Commands;
                var states = new Dictionary<int, ForEachCommand.IterationState>();
                for (int i = 0; i < commands.Count; i++)
                {
                    if (commands[i] is ForEachCommand loop)
                        states[i] = loop.CaptureState();
                }
                return states;
            }

            private static void ResetLoopStates(NovelScript script)
            {
                foreach (Command command in script.Commands)
                {
                    if (command is ForEachCommand loop)
                        loop.RestoreState(default);
                }
            }

            private static void RestoreLoopStates(NovelScript script,
                Dictionary<int, ForEachCommand.IterationState> loopStates)
            {
                if (loopStates == null)
                    return;
                IReadOnlyList<Command> commands = script.Commands;
                foreach (KeyValuePair<int, ForEachCommand.IterationState> pair in loopStates)
                {
                    if (pair.Key >= 0 && pair.Key < commands.Count && commands[pair.Key] is ForEachCommand loop)
                        loop.RestoreState(pair.Value);
                }
            }

            private void RestoreGosubDepths(int[] gosubDepths)
            {
                Context.GosubFrameDepths.Clear();
                if (gosubDepths == null)
                    return;
                for (int i = gosubDepths.Length - 1; i >= 0; i--)
                    Context.GosubFrameDepths.Push(gosubDepths[i]);
            }
        }

        private sealed class CountingDialogue : IDialoguePresenter
        {
            public int Words;

            public IEnumerator ShowLine(string characterId, string text, string emotion, string position, bool alreadyRead, float voiceSeconds)
            {
                Words += string.IsNullOrWhiteSpace(text)
                    ? 0
                    : text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
                yield break;
            }

            public IEnumerator ShowActor(string characterId, string emotion, string position) { yield break; }
            public IEnumerator HideActor(string position) { yield break; }
            public IEnumerator HideAllActors() { yield break; }
        }

        private sealed class PolicyChoices : IChoicePresenter
        {
            public Func<int, int> Policy = _ => 0;

            public IEnumerator PresentChoices(IReadOnlyList<string> optionTexts, Action<int> onSelected)
            {
                onSelected(Policy(optionTexts.Count));
                yield break;
            }
        }

        private sealed class Instant : IAudioPresenter, IBackgroundPresenter, ITimingPresenter
        {
            public static readonly Instant Instance = new();
            public IEnumerator PlayMusic(string trackId) { yield break; }
            public IEnumerator StopMusic() { yield break; }
            public IEnumerator PlaySfx(string clipId) { yield break; }
            public float PlayLineVoice(string clipId) => 0f;
            public void PlayVoice(string clipId) { }
            public void StopLineVoice() { }
            public IEnumerator ShowBackground(string backgroundId) { yield break; }
            public IEnumerator ShowCg(string cgId) { yield break; }
            public IEnumerator HideCg() { yield break; }
            public IEnumerator Wait(float seconds) { yield break; }
        }
    }
}
