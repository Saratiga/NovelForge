using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.Editor
{
    public static class DslAutocompleteProvider
    {
        // Statement-start keywords: what can begin a code line. Expression-only words are offered
        // separately, inside an expression, so 'and' is not suggested where 'jump' belongs.
        private static readonly string[] StatementKeywords =
        {
            "label", "jump", "gosub", "set", "if", "elseif", "else", "endif",
            "while", "endwhile", "for", "endfor", "break", "continue",
            "function", "endfunction", "return", "local", "params", "choice", "include", "end",
        };

        private static readonly string[] ExpressionKeywords = { "and", "or", "not", "true", "false", "null" };

        private static readonly Regex FunctionDeclaration =
            new($@"^\s*function\s+({DslGrammar.Identifier})\s*\(", RegexOptions.Compiled);

        private static readonly Regex FunctionParameters =
            new($@"^\s*function\s+{DslGrammar.Identifier}\s*\(([^)]*)\)", RegexOptions.Compiled);

        private static readonly Regex SetTarget =
            new($@"^\s*set\s+({DslGrammar.Identifier})", RegexOptions.Compiled);

        private static readonly Regex ForVariable =
            new($@"^\s*for\s+({DslGrammar.Identifier})\s+in\b", RegexOptions.Compiled);

        private static readonly Regex NameList = new(@"^\s*(?:local|params)\s+(.+)$", RegexOptions.Compiled);

        private static readonly Regex CallArguments =
            new($@"^{DslGrammar.Identifier}\s*\([^)]*$", RegexOptions.Compiled);

        // A choice option's condition starts after the quoted text: "text" [@id] if <expr> -> label.
        private static readonly Regex ChoiceCondition = new(@"(?:^|\s)if(?:\s|$)", RegexOptions.Compiled);

        public static IReadOnlyList<string> GetCandidates(string source, int cursorPosition, IEnumerable<string> commands, IEnumerable<string> characters)
        {
            string partial = ExtractPartialWord(source, cursorPosition);
            string linePrefix = ExtractLinePrefix(source, cursorPosition);

            var allCandidates = new List<string>();
            allCandidates.AddRange(commands ?? Enumerable.Empty<string>());
            allCandidates.AddRange(characters ?? Enumerable.Empty<string>());
            allCandidates.AddRange(ExtractLabels(source));

            if (IsLineStart(linePrefix, partial) && partial.Length > 0)
                AddPrefixMatches(allCandidates, StatementKeywords, partial);

            if (IsExpressionContext(linePrefix))
            {
                AddPrefixMatches(allCandidates, ExpressionKeywords, partial);
                allCandidates.AddRange(ExtractFunctionNames(source));
                allCandidates.AddRange(ExtractVariableNames(source));
            }

            var startsWith = new List<string>();
            var contains = new List<string>();
            var seen = new HashSet<string>();

            foreach (string candidate in allCandidates)
            {
                if (string.IsNullOrEmpty(candidate) || !seen.Add(candidate))
                    continue;

                if (candidate.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    startsWith.Add(candidate);
                else if (candidate.IndexOf(partial, StringComparison.OrdinalIgnoreCase) >= 0)
                    contains.Add(candidate);
            }

            startsWith.Sort(StringComparer.OrdinalIgnoreCase);
            contains.Sort(StringComparer.OrdinalIgnoreCase);

            startsWith.AddRange(contains);
            return startsWith;
        }

        private static void AddPrefixMatches(List<string> candidates, IReadOnlyList<string> options, string partial)
        {
            foreach (string option in options)
            {
                if (option.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    candidates.Add(option);
            }
        }

        private static string ExtractPartialWord(string source, int cursorPosition)
        {
            if (string.IsNullOrEmpty(source) || cursorPosition <= 0)
                return string.Empty;

            int clampedCursor = Mathf.Clamp(cursorPosition, 0, source.Length);
            int start = clampedCursor;
            while (start > 0 && IsWordChar(source[start - 1]))
                start--;

            return source.Substring(start, clampedCursor - start);
        }

        // The text of the caret's line up to the caret: the context the completion is asked for.
        private static string ExtractLinePrefix(string source, int cursorPosition)
        {
            if (string.IsNullOrEmpty(source) || cursorPosition <= 0)
                return string.Empty;

            int clampedCursor = Mathf.Clamp(cursorPosition, 0, source.Length);
            int newline = source.LastIndexOf('\n', clampedCursor - 1);
            int start = newline + 1;
            return source.Substring(start, clampedCursor - start);
        }

        private static bool IsLineStart(string linePrefix, string partial)
        {
            int wordStart = linePrefix.Length - partial.Length;
            return wordStart >= 0 && linePrefix.Substring(0, wordStart).Trim().Length == 0;
        }

        private static bool IsExpressionContext(string linePrefix)
        {
            if (string.IsNullOrEmpty(linePrefix))
                return false;

            if (IsInsideInterpolation(linePrefix))
                return true;

            string trimmed = linePrefix.TrimStart();
            if (trimmed.Length == 0)
                return false;

            // A conditional choice option: the condition is an expression.
            if (trimmed[0] == '"')
            {
                int closeQuote = FindClosingQuote(trimmed, 0);
                if (closeQuote < 0)
                    return false;
                return ChoiceCondition.IsMatch(trimmed.Substring(closeQuote + 1));
            }

            if (StartsWithKeyword(trimmed, "if") || StartsWithKeyword(trimmed, "elseif")
                || StartsWithKeyword(trimmed, "while") || StartsWithKeyword(trimmed, "return"))
                return true;

            if (ForVariable.IsMatch(trimmed))
                return true;

            if (StartsWithKeyword(trimmed, "set") && HasAssignmentOperator(trimmed))
                return true;

            // Arguments of a call are expressions; 'function (...)'-style declarations are not.
            return !StartsWithKeyword(trimmed, "function")
                && !StartsWithKeyword(trimmed, "local")
                && !StartsWithKeyword(trimmed, "params")
                && CallArguments.IsMatch(trimmed);
        }

        private static bool IsInsideInterpolation(string linePrefix)
        {
            int depth = 0;
            for (int i = 0; i < linePrefix.Length; i++)
            {
                char c = linePrefix[i];
                if (c == '\\')
                {
                    i++;   // an escaped brace does not open or close an interpolation
                    continue;
                }

                if (c == '{')
                    depth++;
                else if (c == '}' && depth > 0)
                    depth--;
            }
            return depth > 0;
        }

        private static bool HasAssignmentOperator(string trimmed)
        {
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (c == '=')
                {
                    bool partOfComparison = (i > 0 && (trimmed[i - 1] == '=' || trimmed[i - 1] == '!'
                                                       || trimmed[i - 1] == '<' || trimmed[i - 1] == '>'))
                                            || (i + 1 < trimmed.Length && trimmed[i + 1] == '=');
                    if (!partOfComparison)
                        return true;
                }
                else if ((c == '+' || c == '-' || c == '*' || c == '/' || c == '%')
                         && i + 1 < trimmed.Length && trimmed[i + 1] == '=')
                {
                    return true;
                }
            }
            return false;
        }

        private static int FindClosingQuote(string text, int openQuote)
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

        private static bool StartsWithKeyword(string text, string keyword)
        {
            if (!text.StartsWith(keyword, StringComparison.Ordinal))
                return false;
            return text.Length == keyword.Length || !IsWordChar(text[keyword.Length]);
        }

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        private static IEnumerable<string> ExtractLabels(string source)
        {
            if (string.IsNullOrEmpty(source))
                yield break;

            foreach (string line in source.Replace("\r\n", "\n").Split('\n'))
            {
                if (DslGrammar.TryParseLabel(line.Trim(), out string name))
                    yield return name;
            }
        }

        private static IEnumerable<string> ExtractFunctionNames(string source)
        {
            if (string.IsNullOrEmpty(source))
                yield break;

            foreach (string line in source.Replace("\r\n", "\n").Split('\n'))
            {
                Match match = FunctionDeclaration.Match(line.Trim());
                if (match.Success)
                    yield return match.Groups[1].Value;
            }
        }

        private static IEnumerable<string> ExtractVariableNames(string source)
        {
            if (string.IsNullOrEmpty(source))
                yield break;

            foreach (string raw in source.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();

                Match match = SetTarget.Match(line);
                if (match.Success)
                {
                    yield return match.Groups[1].Value;
                    continue;
                }

                match = ForVariable.Match(line);
                if (match.Success)
                {
                    yield return match.Groups[1].Value;
                    continue;
                }

                match = NameList.Match(line);
                if (match.Success)
                {
                    foreach (string name in Names(match.Groups[1].Value))
                        yield return name;
                    continue;
                }

                match = FunctionParameters.Match(line);
                if (match.Success)
                {
                    foreach (string name in Names(match.Groups[1].Value))
                        yield return name;
                }
            }
        }

        private static IEnumerable<string> Names(string commaSeparated)
        {
            foreach (string part in commaSeparated.Split(','))
            {
                string name = part.Trim();
                if (DslGrammar.IsIdentifier(name))
                    yield return name;
            }
        }
    }
}
