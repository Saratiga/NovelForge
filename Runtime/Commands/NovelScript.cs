using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class NovelScript
    {
        public const int FinishedOffset = int.MaxValue;

        private readonly List<(int start, string name)> _labelsByStart = new();
        private readonly IReadOnlyList<int> _lines;
        private readonly IReadOnlyList<string> _texts;

        private static readonly IReadOnlyDictionary<string, FunctionDefinition> NoFunctions =
            new Dictionary<string, FunctionDefinition>(StringComparer.Ordinal);

        private Dictionary<string, string> _sourceTexts;

        public IReadOnlyList<Command> Commands { get; }
        public IReadOnlyDictionary<string, int> Labels { get; }

        // The script's 'function' declarations, so an expression evaluated by a command can call
        // them (Ruling 20). Empty when the script defines none.
        public IReadOnlyDictionary<string, FunctionDefinition> Functions { get; }

        // Where each command was compiled from, one entry per command. With 'include' the commands of
        // one NovelScript come from several files, so this is the per-command file attribution that
        // Command.Source carries; LineOf gives the line within that command's own file.
        public IReadOnlyList<SourceRef> SourceRefs { get; }

        public NovelScript(IReadOnlyList<Command> commands, IReadOnlyDictionary<string, int> labels,
            IReadOnlyList<int> lines = null, IReadOnlyList<string> commandTexts = null,
            IReadOnlyDictionary<string, FunctionDefinition> functions = null)
        {
            Commands = commands;
            Labels = labels;
            Functions = functions ?? NoFunctions;
            _lines = lines;
            _texts = commandTexts;
            SourceRefs = BuildSourceRefs(commands);

            foreach (var pair in labels)
                _labelsByStart.Add((pair.Value, pair.Key));
            _labelsByStart.Sort((a, b) => a.start != b.start ? a.start.CompareTo(b.start) : string.CompareOrdinal(a.name, b.name));
        }

        // The text a line or a choice option has in the script; null for an id it does not hold.
        public string SourceTextOf(string lineId)
        {
            if (lineId == null)
                return null;
            _sourceTexts ??= BuildSourceTexts();
            return _sourceTexts.TryGetValue(lineId, out string text) ? text : null;
        }

        private static SourceRef[] BuildSourceRefs(IReadOnlyList<Command> commands)
        {
            var refs = new SourceRef[commands.Count];
            for (int i = 0; i < commands.Count; i++)
                refs[i] = commands[i].Source;
            return refs;
        }

        private Dictionary<string, string> BuildSourceTexts()
        {
            var texts = new Dictionary<string, string>();
            foreach (Command command in Commands)
            {
                if (command is SayLineCommand line)
                {
                    texts[line.LineId] = line.SourceText;
                }
                else if (command is ChoiceCommand choice)
                {
                    for (int i = 0; i < choice.OptionIds.Count; i++)
                        texts[choice.OptionIds[i]] = choice.OptionTexts[i];
                }
            }
            return texts;
        }

        // The 1-based source line a command was compiled from; 0 when out of range or when the script was built
        // without line information.
        public int LineOf(int commandIndex) =>
            _lines != null && commandIndex >= 0 && commandIndex < _lines.Count ? _lines[commandIndex] : 0;

        // A hash of what a saved position depends on: the source lines of the commands from the start of its label
        // (command 0 before the first label) up to the position's command. Edits elsewhere, comments, blank lines,
        // indentation and @id tags leave it unchanged. Null when the script has no line texts, when the position does
        // not resolve exactly, or for the finished position.
        public string SegmentHash(ScriptPosition position)
        {
            if (_texts == null || position.Offset < 0 || position.Offset == FinishedOffset)
                return null;

            int start = 0, end = Commands.Count;
            if (position.Label != null)
            {
                if (!Labels.TryGetValue(position.Label, out start))
                    return null;
            }
            foreach (var entry in _labelsByStart)
            {
                if (entry.start > start)
                {
                    end = entry.start;
                    break;
                }
            }
            if (position.Label == null && _labelsByStart.Count > 0)
                end = _labelsByStart[0].start;

            int index = start + position.Offset;
            if (index >= end || index >= _texts.Count)
                return null;

            var segment = new StringBuilder();
            for (int i = start; i <= index; i++)
            {
                if (i > start)
                    segment.Append('\n');
                // Only a line of text has an id tag, and only its first " @word" is one; elsewhere it is plain text.
                segment.Append(Commands[i] is SayLineCommand
                    ? DslGrammar.SpacedIdTag.Replace(_texts[i], string.Empty, 1)
                    : _texts[i]);
            }
            return Fnv1a64Hex(segment.ToString());
        }

        // FNV-1a, 64 bits, over UTF-8; string.GetHashCode differs between runs.
        internal static string Fnv1a64Hex(string text)
        {
            ulong hash = 14695981039346656037UL;
            foreach (byte b in Encoding.UTF8.GetBytes(text))
            {
                hash ^= b;
                hash *= 1099511628211UL;
            }
            return hash.ToString("x16");
        }

        public ScriptPosition ToPosition(int commandIndex)
        {
            if (commandIndex >= Commands.Count)
                return new ScriptPosition { Label = null, Offset = FinishedOffset };

            (int start, string name) owner = (-1, null);
            foreach (var entry in _labelsByStart)
            {
                if (entry.start > commandIndex)
                    break;
                if (entry.start > owner.start)
                    owner = entry;
            }

            return owner.name == null
                ? new ScriptPosition { Label = null, Offset = commandIndex }
                : new ScriptPosition { Label = owner.name, Offset = commandIndex - owner.start };
        }

        public bool TryResolve(ScriptPosition position, out int commandIndex)
        {
            if (position.Offset < 0)
            {
                commandIndex = -1;
                return false;
            }

            if (position.Label == null)
                return ResolveBeforeFirstLabel(position.Offset, out commandIndex);

            if (!Labels.TryGetValue(position.Label, out int start))
            {
                commandIndex = -1;
                return false;
            }

            int end = Commands.Count;
            foreach (var entry in _labelsByStart)
            {
                if (entry.start > start)
                {
                    end = entry.start;
                    break;
                }
            }

            if (start + position.Offset < end || position.Offset == 0)
            {
                commandIndex = start + position.Offset;
                return true;
            }

            Debug.LogWarning($"NovelForge: saved position in label '{position.Label}' at offset {position.Offset} is past the end of that label — resuming at the label start.");
            commandIndex = start;
            return true;
        }

        // Like TryResolve, but only for a position that still means the same place: an offset that no longer fits inside its
        // label fails instead of falling back to the label's start, and nothing is logged. The finished position resolves.
        internal bool TryResolveExact(ScriptPosition position, out int commandIndex)
        {
            commandIndex = -1;
            if (position.Offset < 0)
                return false;
            if (position.Label == null && position.Offset == FinishedOffset)
            {
                commandIndex = Commands.Count;
                return true;
            }

            int start = 0;
            if (position.Label != null && !Labels.TryGetValue(position.Label, out start))
                return false;
            int end = Commands.Count;
            foreach (var entry in _labelsByStart)
            {
                if (entry.start > start || (position.Label == null && entry.start >= start))
                {
                    end = entry.start;
                    break;
                }
            }
            if (position.Offset >= end - start)
                return false;
            commandIndex = start + position.Offset;
            return true;
        }

        // Any offset at or past the end means "finished" — including the FinishedOffset
        // sentinel, so a finished save stays finished after the script grows.
        private bool ResolveBeforeFirstLabel(int offset, out int commandIndex)
        {
            if (offset >= Commands.Count)
            {
                commandIndex = Commands.Count;
                return true;
            }

            int firstLabelStart = _labelsByStart.Count > 0 ? _labelsByStart[0].start : Commands.Count;
            if (offset < firstLabelStart || offset == 0)
            {
                commandIndex = offset;
                return true;
            }

            Debug.LogWarning($"NovelForge: saved position before the first label at offset {offset} is past the start of the first label — resuming at the start of the script.");
            commandIndex = 0;
            return true;
        }
    }
}
