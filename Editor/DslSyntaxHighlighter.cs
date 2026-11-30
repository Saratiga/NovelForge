using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using UnityEditor;

namespace NovelForge.Editor
{
    public static class DslSyntaxHighlighter
    {
        private static readonly HashSet<string> Keywords = new(DslGrammar.Keywords);

        // Compound operators must be matched before their one-character prefixes.
        private static readonly string[] TwoCharacterOperators =
        {
            "->", "==", "!=", "<=", ">=", "+=", "-=", "*=", "/=", "%=",
        };

        public static string ToRichText(string source)
        {
            if (string.IsNullOrEmpty(source))
                return source ?? string.Empty;

            string[] lines = source.Replace("\r\n", "\n").Split('\n');
            var result = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) result.Append('\n');
                result.Append(HighlightLine(lines[i]));
            }
            return result.ToString();
        }

        private static string HighlightLine(string line)
        {
            string trimmed = line.TrimStart();
            int indent = line.Length - trimmed.Length;
            var spans = new List<(int start, int length, string color)>();

            if (trimmed.Length == 0)
                return line;

            if (trimmed.StartsWith("//"))
            {
                spans.Add((indent, trimmed.Length, CommentColor));
                return Render(line, spans);
            }

            var narrationMatch = DslLinePatterns.NarrationLine.Match(trimmed);
            if (narrationMatch.Success)
            {
                spans.Add((indent, 1, KeywordColor));
                Group restGroup = narrationMatch.Groups[1];
                AddProseSpans(restGroup.Value, indent + restGroup.Index, spans,
                    allowEmotion: false, allowPosition: false);
                return Render(line, spans);
            }

            var dialogueMatch = DslLinePatterns.DialogueLine.Match(trimmed);
            if (dialogueMatch.Success)
            {
                var idGroup = dialogueMatch.Groups[1];
                spans.Add((indent + idGroup.Index, idGroup.Length, CharacterIdColor));

                Group restGroup = dialogueMatch.Groups[2];
                AddProseSpans(restGroup.Value, indent + restGroup.Index, spans,
                    allowEmotion: true, allowPosition: true);
                return Render(line, spans);
            }

            // A line that starts with a quoted string is a choice option: "text" [@id] [if expr] -> label.
            if (trimmed[0] == '"')
            {
                AddChoiceOptionSpans(trimmed, indent, spans);
                return Render(line, spans);
            }

            AddCodeSpans(trimmed, indent, spans, colorFirstWordAsCommand: true);
            return Render(line, spans);
        }

        // --- Prose (dialogue and narration) ----------------------------------------------------

        private static void AddProseSpans(string text, int offset, List<(int start, int length, string color)> spans,
            bool allowEmotion, bool allowPosition)
        {
            if (allowEmotion)
            {
                var emotionMatch = DslGrammar.EmotionTag.Match(text);
                if (emotionMatch.Success)
                    spans.Add((offset + emotionMatch.Index, emotionMatch.Length, TagColor));
            }

            var idTagMatch = DslGrammar.IdTag.Match(text);
            if (idTagMatch.Success)
                spans.Add((offset + idTagMatch.Index, idTagMatch.Length, TagColor));

            if (allowPosition)
            {
                int end = text.Length;
                for (;;)
                {
                    Match tag = DslGrammar.TransformTag.Match(text.Substring(0, end));
                    if (!tag.Success)
                        break;
                    spans.Add((offset + tag.Index, tag.Length, KeywordColor));
                    end = tag.Index;
                }
                var posMatch = DslGrammar.TrailingPosition.Match(text.Substring(0, end));
                if (posMatch.Success)
                    spans.Add((offset + posMatch.Index, posMatch.Length, KeywordColor));
            }

            // Escapes and interpolations are the only code-like constructs inside prose.
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];

                if (c == '\\' && TryMatchEscape(text, i, out int escapeLength))
                {
                    spans.Add((offset + i, escapeLength, EscapeColor));
                    i += escapeLength;
                    continue;
                }

                if (c == '{')
                {
                    int close = FindInterpolationEnd(text, i);
                    if (close > i)
                    {
                        spans.Add((offset + i, 1, OperatorColor));
                        spans.Add((offset + close, 1, OperatorColor));
                        AddCodeSpans(text.Substring(i + 1, close - i - 1), offset + i + 1, spans,
                            colorFirstWordAsCommand: false);
                        i = close + 1;
                        continue;
                    }
                }

                i++;
            }
        }

        // --- Choice options --------------------------------------------------------------------

        private static void AddChoiceOptionSpans(string text, int offset, List<(int start, int length, string color)> spans)
        {
            int quoteEnd = FindStringEnd(text, 0);
            if (quoteEnd < 0)
            {
                AddCodeSpans(text, offset, spans, colorFirstWordAsCommand: true);
                return;
            }

            spans.Add((offset, quoteEnd + 1, StringLiteralColor));

            int arrow = FindTopLevelArrow(text, quoteEnd + 1);
            int headerEnd = arrow >= 0 ? arrow : text.Length;
            string header = text.Substring(quoteEnd + 1, headerEnd - quoteEnd - 1);

            var idMatch = DslGrammar.IdTag.Match(header);
            if (idMatch.Success)
                spans.Add((offset + quoteEnd + 1 + idMatch.Index, idMatch.Length, TagColor));

            var ifMatch = ChoiceCondition.Match(header);
            if (ifMatch.Success)
            {
                int ifLocal = ifMatch.Index + (ifMatch.Value[0] == ' ' ? 1 : 0);
                spans.Add((offset + quoteEnd + 1 + ifLocal, 2, KeywordColor));

                int expressionStart = quoteEnd + 1 + ifMatch.Index + ifMatch.Length;
                if (expressionStart < headerEnd)
                {
                    AddCodeSpans(text.Substring(expressionStart, headerEnd - expressionStart),
                        offset + expressionStart, spans, colorFirstWordAsCommand: false);
                }
            }

            if (arrow < 0)
                return;

            spans.Add((offset + arrow, 2, OperatorColor));

            int target = arrow + 2;
            while (target < text.Length && (text[target] == ' ' || text[target] == '\t'))
                target++;
            int targetEnd = target;
            while (targetEnd < text.Length && IsIdentifierPart(text[targetEnd]))
                targetEnd++;
            if (targetEnd > target)
                spans.Add((offset + target, targetEnd - target, LabelColor));
        }

        private static int FindTopLevelArrow(string text, int start)
        {
            int depth = 0;
            bool inString = false;

            for (int i = start; i + 1 < text.Length; i++)
            {
                char c = text[i];

                if (inString)
                {
                    if (c == '\\')
                        i++;
                    else if (c == '"')
                        inString = false;
                    continue;
                }

                if (c == '\\')
                {
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                    continue;
                }

                if (c == '{')
                {
                    depth++;
                    continue;
                }

                if (c == '}' && depth > 0)
                {
                    depth--;
                    continue;
                }

                if (depth == 0 && c == '-' && text[i + 1] == '>')
                    return i;
            }

            return -1;
        }

        // --- Code lines and expressions ---------------------------------------------------------

        private static void AddCodeSpans(string text, int offset, List<(int start, int length, string color)> spans,
            bool colorFirstWordAsCommand)
        {
            int i = 0;
            bool atFirstWord = true;

            while (i < text.Length)
            {
                char c = text[i];

                if (c == ' ' || c == '\t' || c == '\r')
                {
                    i++;
                    continue;
                }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/'
                    && (i == 0 || text[i - 1] == ' ' || text[i - 1] == '\t'))
                {
                    spans.Add((offset + i, text.Length - i, CommentColor));
                    return;
                }

                if (c == '"')
                {
                    int stringEnd = FindStringEnd(text, i);
                    if (stringEnd > i)
                    {
                        spans.Add((offset + i, stringEnd - i + 1, StringLiteralColor));
                        i = stringEnd + 1;
                        atFirstWord = false;
                        continue;
                    }

                    i++;
                    atFirstWord = false;
                    continue;
                }

                if (c == '\\' && TryMatchEscape(text, i, out int escapeLength))
                {
                    spans.Add((offset + i, escapeLength, EscapeColor));
                    i += escapeLength;
                    continue;
                }

                if (IsIdentifierStart(c))
                {
                    int wordStart = i;
                    i++;
                    while (i < text.Length && IsIdentifierPart(text[i]))
                        i++;

                    if (Keywords.Contains(text.Substring(wordStart, i - wordStart)))
                        spans.Add((offset + wordStart, i - wordStart, KeywordColor));
                    else if (atFirstWord && colorFirstWordAsCommand)
                        spans.Add((offset + wordStart, i - wordStart, CommandColor));

                    atFirstWord = false;
                    continue;
                }

                if (IsDigit(c) || (c == '.' && i + 1 < text.Length && IsDigit(text[i + 1])))
                {
                    i = ScanNumber(text, i);
                    atFirstWord = false;
                    continue;
                }

                if (TryMatchOperator(text, i, out int operatorLength))
                {
                    spans.Add((offset + i, operatorLength, OperatorColor));
                    i += operatorLength;
                    atFirstWord = false;
                    continue;
                }

                i++;
                atFirstWord = false;
            }
        }

        private static int ScanNumber(string text, int index)
        {
            int i = index;

            if (text[i] == '.')
                i++;
            while (i < text.Length && IsDigit(text[i]))
                i++;

            if (i + 1 < text.Length && text[i] == '.' && IsDigit(text[i + 1]))
            {
                i++;
                while (i < text.Length && IsDigit(text[i]))
                    i++;
            }

            if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
            {
                int exponent = i + 1;
                if (exponent < text.Length && (text[exponent] == '+' || text[exponent] == '-'))
                    exponent++;
                if (exponent < text.Length && IsDigit(text[exponent]))
                {
                    i = exponent;
                    while (i < text.Length && IsDigit(text[i]))
                        i++;
                }
            }

            return i;
        }

        private static bool TryMatchOperator(string text, int index, out int length)
        {
            foreach (string op in TwoCharacterOperators)
            {
                if (MatchesAt(text, index, op))
                {
                    length = op.Length;
                    return true;
                }
            }

            char c = text[index];
            if (c == '=' || c == '<' || c == '>' || c == '+' || c == '-' || c == '*'
                || c == '/' || c == '%' || c == '!')
            {
                length = 1;
                return true;
            }

            length = 0;
            return false;
        }

        // The index of the closing quote, or -1 when the string is unterminated.
        private static int FindStringEnd(string text, int openQuote)
        {
            for (int i = openQuote + 1; i < text.Length; i++)
            {
                if (text[i] == '\\')
                {
                    i++;
                    continue;
                }

                if (text[i] == '"')
                    return i;
            }
            return -1;
        }

        // The index of the '}' closing the '{' at openIndex, or -1.
        private static int FindInterpolationEnd(string text, int openIndex)
        {
            int depth = 0;
            bool inString = false;

            for (int i = openIndex; i < text.Length; i++)
            {
                char c = text[i];

                if (c == '\\')
                {
                    i++;
                    continue;
                }

                if (inString)
                {
                    if (c == '"')
                        inString = false;
                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                    continue;
                }

                if (c == '{')
                    depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                        return i;
                }
            }

            return -1;
        }

        // A known escape: \#, \@, \{, \left, \right, \center or a transform keyword (\at, \y, \scale, \z).
        private static bool TryMatchEscape(string text, int index, out int length)
        {
            length = 0;
            if (index < 0 || index + 1 >= text.Length || text[index] != '\\')
                return false;

            char next = text[index + 1];
            if (next == '#' || next == '@' || next == '{')
            {
                length = 2;
                return true;
            }

            if (MatchesAt(text, index + 1, "left"))
            {
                length = 5;
                return true;
            }
            if (MatchesAt(text, index + 1, "right"))
            {
                length = 6;
                return true;
            }
            if (MatchesAt(text, index + 1, "center"))
            {
                length = 7;
                return true;
            }
            if (MatchesAt(text, index + 1, "scale"))
            {
                length = 6;
                return true;
            }
            if (MatchesAt(text, index + 1, "at"))
            {
                length = 3;
                return true;
            }
            if (MatchesAt(text, index + 1, "y"))
            {
                length = 2;
                return true;
            }
            if (MatchesAt(text, index + 1, "z"))
            {
                length = 2;
                return true;
            }

            return false;
        }

        private static bool MatchesAt(string text, int index, string word)
        {
            if (index < 0 || index + word.Length > text.Length)
                return false;
            return string.CompareOrdinal(text, index, word, 0, word.Length) == 0;
        }

        private static bool IsDigit(char c) => c >= '0' && c <= '9';

        private static bool IsIdentifierStart(char c) =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';

        private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || IsDigit(c);

        // No escaping: Unity's rich text tag parser does not decode HTML entities
        // (&lt;/&gt;/&amp; display as those literal characters, not </>/&), so escaping
        // this way would corrupt ordinary DSL syntax on screen — "->" (used on every
        // choice-option line) would show as "-&gt;" instead of an arrow. '<'/'>'/'&' are
        // otherwise inert to Unity's tag parser unless they form a complete recognized tag
        // (<color=...>, <b>, etc.), which normal dialogue text is not expected to contain.
        private static string Render(string line, List<(int start, int length, string color)> spans)
        {
            if (spans.Count == 0)
                return line;

            spans.Sort((a, b) => a.start.CompareTo(b.start));

            var sb = new StringBuilder();
            int cursor = 0;
            foreach (var span in spans)
            {
                if (span.start < cursor)
                    continue;
                sb.Append(line, cursor, span.start - cursor);
                sb.Append("<color=").Append(span.color).Append('>');
                sb.Append(line, span.start, span.length);
                sb.Append("</color>");
                cursor = span.start + span.length;
            }
            sb.Append(line, cursor, line.Length - cursor);
            return sb.ToString();
        }

        private static readonly Regex ChoiceCondition = new(@"(?:^|\s)if(?:\s|$)", RegexOptions.Compiled);

        private static string KeywordColor => EditorGUIUtility.isProSkin ? "#569CD6" : "#0000FF";
        private static string CommentColor => EditorGUIUtility.isProSkin ? "#6A9955" : "#008000";
        private static string CharacterIdColor => EditorGUIUtility.isProSkin ? "#4EC9B0" : "#267F99";
        private static string CommandColor => EditorGUIUtility.isProSkin ? "#DCDCAA" : "#795E26";
        private static string TagColor => EditorGUIUtility.isProSkin ? "#C586C0" : "#AF00DB";
        private static string StringLiteralColor => EditorGUIUtility.isProSkin ? "#CE9178" : "#A31515";
        private static string LabelColor => EditorGUIUtility.isProSkin ? "#D7BA7D" : "#800000";
        private static string OperatorColor => EditorGUIUtility.isProSkin ? "#D4D4D4" : "#000000";
        private static string EscapeColor => EditorGUIUtility.isProSkin ? "#B5CEA8" : "#098658";
    }
}
