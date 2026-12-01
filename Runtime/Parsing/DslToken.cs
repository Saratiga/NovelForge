namespace NovelForge.Runtime
{
    public enum TokenKind
    {
        Eof,
        Newline,
        Identifier,
        Number,
        String,
        Symbol,
        InterpolationStart,
        InterpolationEnd,
        EffectStart,
        EffectEnd
    }

    // A lexical token. Text is the raw source slice: strings keep their quotes, escapes keep
    // their backslash, and nothing is unescaped here (the parser decides what a token means).
    // Line and Column are 1-based positions of the token's first character.
    // Escaped marks a token that carries a backslash escape (\#, \@, \{, \left, ...).
    public struct Token
    {
        public TokenKind Kind;
        public string Text;
        public int Line;
        public int Column;
        public bool Escaped;

        public Token(TokenKind kind, string text, int line, int column, bool escaped = false)
        {
            Kind = kind;
            Text = text;
            Line = line;
            Column = column;
            Escaped = escaped;
        }
    }
}
