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
            bool logging = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;
            try
            {
                walk.RunSegment(null, null, -1);
                while (walk.Pending.Count > 0)
                {
                    var (snapshot, variables, answer) = walk.Pending.Pop();
                    walk.RunSegment(snapshot, variables, answer);
                }
            }
            finally
            {
                Debug.unityLogger.logEnabled = logging;
            }
            return new WalkResult { Endings = walk.Endings, Issues = walk.Issues, StatesVisited = walk.StatesVisited };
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
            public readonly Stack<(PlaybackSnapshot, IReadOnlyDictionary<string, object>, int)> Pending = new();
            public int StatesVisited;

            private readonly NovelScript _script;
            private readonly int _maxSteps, _maxStates;
            private readonly HashSet<string> _seen = new();
            private bool _capReported;

            public Walk(NovelScript script, int maxSteps, int maxStates)
            {
                _script = script;
                _maxSteps = maxSteps;
                _maxStates = maxStates;
            }

            public void RunSegment(PlaybackSnapshot? snapshot, IReadOnlyDictionary<string, object> variables, int answer)
            {
                var session = new Session(_script, snapshot, variables);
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
                    if (StatesVisited >= _maxStates)
                    {
                        if (!_capReported)
                        {
                            _capReported = true;
                            Issues.Add(new ScriptIssue(_script.LineOf(at.PointerIndex), ScriptIssueKind.Loop,
                                $"more than {_maxStates} choice states: a choice loop changes state every lap"));
                        }
                    }
                    else if (_seen.Add(Key(at, vars)))
                    {
                        StatesVisited++;
                        for (int i = count - 1; i >= 0; i--)
                            Pending.Push((at, vars, i));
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

        private static string Key(PlaybackSnapshot snapshot, IReadOnlyDictionary<string, object> variables) =>
            snapshot.PointerIndex + "|" + string.Join(",", snapshot.CallStack ?? Array.Empty<int>()) + "|" + Describe(variables);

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

            public Session(NovelScript script, PlaybackSnapshot? snapshot, IReadOnlyDictionary<string, object> variables)
            {
                Context.Dialogue = Dialogue;
                Context.Choices = Choices;
                Context.Audio = Instant.Instance;
                Context.Backgrounds = Instant.Instance;
                Context.Timing = Instant.Instance;
                if (variables != null)
                    Context.Variables.Import(variables);
                Controller = new PlaybackController(script, Context);
                if (snapshot.HasValue)
                    Controller.RestoreSnapshot(snapshot.Value);
            }
        }

        private sealed class CountingDialogue : IDialoguePresenter
        {
            public int Words;

            public IEnumerator ShowLine(string characterId, string text, string emotion, string position, bool alreadyRead)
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
            public IEnumerator ShowBackground(string backgroundId) { yield break; }
            public IEnumerator ShowCg(string cgId) { yield break; }
            public IEnumerator HideCg() { yield break; }
            public IEnumerator Wait(float seconds) { yield break; }
        }
    }
}
