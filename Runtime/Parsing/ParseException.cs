using System;

namespace NovelForge.Runtime
{
    public class ParseException : Exception
    {
        public int LineNumber { get; }
        // The message without its "Line N: " prefix, for tools that show the line separately.
        public string Reason { get; }

        public ParseException(int lineNumber, string message) : base($"Line {lineNumber}: {message}")
        {
            LineNumber = lineNumber;
            Reason = message;
        }
    }
}
