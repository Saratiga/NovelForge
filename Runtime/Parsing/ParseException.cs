using System;

namespace NovelForge.Runtime
{
    public class ParseException : Exception
    {
        public int LineNumber { get; }
        // The message without its "Line N: " prefix, for tools that show the line separately.
        public string Reason { get; }
        // Full source location when the thrower knows it; File may be null.
        public SourceRef Source { get; }

        public ParseException(int lineNumber, string message) : base($"Line {lineNumber}: {message}")
        {
            LineNumber = lineNumber;
            Reason = message;
            Source = new SourceRef { Line = lineNumber };
        }

        public ParseException(SourceRef source, string message) : base(Format(source, message))
        {
            LineNumber = source.Line;
            Reason = message;
            Source = source;
        }

        private static string Format(SourceRef source, string message)
        {
            if (!string.IsNullOrEmpty(source.File))
                return $"{source.File}({source.Line},{source.Column}): {message}";
            return $"Line {source.Line}: {message}";
        }
    }
}
