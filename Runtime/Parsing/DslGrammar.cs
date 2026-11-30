using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NovelForge.Runtime
{
    // Single source of truth for the DSL's lexical rules, shared by the runtime compiler
    // and every Editor tool that reads scripts (graph parser, highlighter, autocomplete).
    internal static class DslGrammar
    {
        public const string Identifier = "[A-Za-z_][A-Za-z0-9_]*";

        public static readonly Regex EmotionTag = new(@"#(\w+)", RegexOptions.Compiled);

        // Anchored to a whitespace-delimited token so an "@" inside a word (an email
        // address like "bob@example.com") is not read as a localization id.
        public static readonly Regex IdTag = new($@"(?<=^|\s)@({Identifier})\b", RegexOptions.Compiled);

        // An id tag with the space before it: what removing a tag from a line takes away.
        public static readonly Regex SpacedIdTag = new($@"\s+@{Identifier}\b", RegexOptions.Compiled);

        public static readonly Regex TrailingPosition = new(@"\b(left|right|center)\b$", RegexOptions.Compiled);

        // One trailing transform tag: 'at 0.35', 'y 0.1', 'scale 1.2', 'z 5'. The number is any form the
        // lexer and float.Parse accept: a sign, a leading dot ('.5', '-.5') and an exponent ('1e3', '-1e3').
        public static readonly Regex TransformTag = new(@"(?<=^|\s)(at|y|scale|z)\s+(-?\d*\.?\d+(?:[eE][+-]?\d+)?)$", RegexOptions.Compiled);

        private static readonly Regex IdentifierOnly = new($"^{Identifier}$", RegexOptions.Compiled);

        public static readonly IReadOnlyList<string> Keywords = Array.AsReadOnly(new[]
        {
            "label", "jump", "gosub", "set", "if", "elseif", "else", "endif",
            "while", "endwhile", "for", "endfor", "in", "break", "continue",
            "function", "endfunction", "return", "local", "params", "choice", "include", "end",
            "and", "or", "not", "true", "false", "null",
        });

        public static bool IsIdentifier(string text) => text != null && IdentifierOnly.IsMatch(text);

        public static bool TryParseLabel(string trimmedLine, out string name)
        {
            name = null;
            if (!trimmedLine.StartsWith("label ", StringComparison.Ordinal))
                return false;
            name = trimmedLine.Substring("label ".Length).Trim();
            return name.Length > 0;
        }

        // True for any line whose first word is "end"; name is null unless the rest is exactly one identifier.
        public static bool TryParseEnd(string trimmedLine, out string name)
        {
            name = null;
            if (trimmedLine != "end" && !trimmedLine.StartsWith("end ", StringComparison.Ordinal))
                return false;
            string rest = trimmedLine.Substring("end".Length).Trim();
            if (IsIdentifier(rest))
                name = rest;
            return true;
        }

        public static bool TryParseJump(string trimmedLine, out string target, out bool isGosub)
        {
            isGosub = trimmedLine.StartsWith("gosub ", StringComparison.Ordinal);
            if (!isGosub && !trimmedLine.StartsWith("jump ", StringComparison.Ordinal))
            {
                target = null;
                return false;
            }
            target = trimmedLine.Substring(isGosub ? "gosub ".Length : "jump ".Length).Trim();
            return true;
        }

        // Where the trailing transform tags and the position word begin (the whitespace before them
        // included), or text.Length when there are none: the place an '@id' tag goes.
        public static int TrailingTagsStart(string text)
        {
            int end = text.Length;
            for (;;)
            {
                Match tag = TransformTag.Match(text.Substring(0, end));
                if (!tag.Success)
                {
                    tag = TrailingPosition.Match(text.Substring(0, end));
                    // A position word glued to what precedes it ("turn-left", "#left") is text, not a tag.
                    if (!tag.Success || (tag.Index > 0 && !char.IsWhiteSpace(text[tag.Index - 1])))
                        return end;
                }
                end = tag.Index;
                while (end > 0 && char.IsWhiteSpace(text[end - 1]))
                    end--;
            }
        }
    }
}
