using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Hand-written tokenizer for the NovelForge DSL.
    ///
    /// The lexer is line-oriented, because the language is: a line starting with '>' is a
    /// narrative line and a line starting with "Speaker:" is a dialogue line. On those lines the
    /// rest of the line is prose, and prose is lexed word by word (whitespace-delimited) - so a
    /// URL such as "https://x.io" stays a single token and its "//" can never be a comment.
    /// Every other line is code: commands, expressions and choice options.
    ///
    /// Rules:
    ///  - "//" starts a comment only at the start of a line or after a space/tab, so
    ///    "https://..." is not cut.
    ///  - In prose '{' opens an interpolation; its body is lexed as code up to the matching '}'
    ///    (InterpolationStart / InterpolationEnd). "\{" is a literal brace.
    ///  - In prose '[name]' and '[/name]' are text-effect markers (EffectStart / EffectEnd); a
    ///    marker also ends the word before it, so "[wave]Hi[/wave]" is marker, word, marker.
    ///  - Numbers: 123, 1.5, .5, 1e3; in prose a whitespace-delimited word may be signed ("-5",
    ///    "-0.5"), because a tag's value there is one word. In code '-' stays a symbol (unary minus).
    ///  - Strings: "..." with the escapes \" \\ \n \t; the raw text including quotes is kept.
    ///  - Escapes \#, \@, \{, \left, \right, \center and the transform keywords \at, \y, \scale, \z
    ///    set Token.Escaped and keep the raw text.
    ///  - Token.Text is always the raw source slice; unescaping is the parser's job.
    /// </summary>
    public class DslLexer
    {
        private const string SingleCharEscapes = "#@{";

        private readonly string _source;
        private readonly string _file;

        private List<Token> _tokens;
        private int _pos;
        private int _line;
        private int _lineStart;

        // Source index where prose starts on the current line, or -1 when the line is code.
        private int _textFrom;
        private bool _inInterpolation;
        private int _braceDepth;

        public DslLexer(string source, string file = null)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _file = file;
        }

        public List<Token> Tokenize()
        {
            _tokens = new List<Token>();
            _pos = 0;
            _line = 1;
            _lineStart = 0;
            _textFrom = -1;
            _inInterpolation = false;
            _braceDepth = 0;

            while (_pos < _source.Length)
            {
                if (_pos == _lineStart)
                    _textFrom = FindProseStart();

                if (IsProse)
                    ScanProseToken();
                else
                    ScanCodeToken();
            }

            if (_inInterpolation)
                throw Error("Unterminated interpolation: missing '}'.");

            _tokens.Add(new Token(TokenKind.Eof, string.Empty, _line, ColumnAt(_pos)));
            return _tokens;
        }

        private bool IsProse => !_inInterpolation && _textFrom >= 0 && _pos >= _textFrom;

        // Decides where prose starts on the line beginning at _lineStart, or -1 for a code line.
        private int FindProseStart()
        {
            int i = _lineStart;
            while (i < _source.Length && IsIndent(_source[i]))
                i++;
            if (i >= _source.Length)
                return -1;
            if (_source[i] == '>')
                return i + 1;

            if (IsIdentifierStart(_source[i]))
            {
                int j = i + 1;
                while (j < _source.Length && IsIdentifierPart(_source[j]))
                    j++;
                if (j < _source.Length && _source[j] == ':')
                    return j + 1;      // "Speaker: prose"
            }

            return -1;
        }

        private void ScanCodeToken()
        {
            char c = _source[_pos];

            if (IsHorizontalSpace(c))
            {
                _pos++;
                return;
            }

            if (c == '\n')
            {
                if (_inInterpolation)
                    throw Error("Unterminated interpolation: missing '}'.");
                _tokens.Add(new Token(TokenKind.Newline, "\n", _line, ColumnAt(_pos)));
                _pos++;
                _line++;
                _lineStart = _pos;
                return;
            }

            if (c == '/' && At(_pos + 1) == '/' && CommentAllowed())
            {
                while (_pos < _source.Length && _source[_pos] != '\n')
                    _pos++;
                return;
            }

            if (c == '"')
            {
                ScanString();
                return;
            }

            if (IsIdentifierStart(c))
            {
                ScanIdentifier();
                return;
            }

            if (IsDigit(c) || (c == '.' && IsDigit(At(_pos + 1))))
            {
                ScanNumber();
                return;
            }

            if (c == '\\' && TryMatchEscape(_pos, out _))
            {
                ScanEscapedWord(prose: false);
                return;
            }

            if (c == '{')
            {
                Emit(TokenKind.Symbol, _pos, 1);
                if (_inInterpolation)
                    _braceDepth++;
                _pos++;
                return;
            }

            if (c == '}')
            {
                if (_inInterpolation && _braceDepth == 0)
                {
                    Emit(TokenKind.InterpolationEnd, _pos, 1);
                    _inInterpolation = false;
                }
                else
                {
                    if (_braceDepth > 0)
                        _braceDepth--;
                    Emit(TokenKind.Symbol, _pos, 1);
                }
                _pos++;
                return;
            }

            if (TryScanTwoCharSymbol())
                return;

            Emit(TokenKind.Symbol, _pos, 1);   // known one-char symbol or an unknown punctuation char
            _pos++;
        }

        private void ScanProseToken()
        {
            char c = _source[_pos];

            if (IsHorizontalSpace(c))
            {
                _pos++;
                return;
            }

            if (c == '\n')
            {
                _tokens.Add(new Token(TokenKind.Newline, "\n", _line, ColumnAt(_pos)));
                _pos++;
                _line++;
                _lineStart = _pos;
                return;
            }

            if (c == '/' && At(_pos + 1) == '/' && CommentAllowed())
            {
                while (_pos < _source.Length && _source[_pos] != '\n')
                    _pos++;
                return;
            }

            if (c == '{')
            {
                Emit(TokenKind.InterpolationStart, _pos, 1);
                _inInterpolation = true;
                _braceDepth = 0;
                _pos++;
                return;
            }

            if (c == '}')
            {
                // A stray '}' in prose: keep it as a symbol; the parser reports it if it matters.
                Emit(TokenKind.Symbol, _pos, 1);
                _pos++;
                return;
            }

            if (c == '[' && TextEffectSyntax.TryParseMarker(_source, _pos, out int markerLength, out _, out bool isOpen))
            {
                Emit(isOpen ? TokenKind.EffectStart : TokenKind.EffectEnd, _pos, markerLength);
                _pos += markerLength;
                return;
            }

            ScanProseWord();
        }

        private void ScanIdentifier()
        {
            int start = _pos;
            _pos++;
            while (_pos < _source.Length && IsIdentifierPart(_source[_pos]))
                _pos++;
            Emit(TokenKind.Identifier, start, _pos - start);
        }

        private void ScanNumber()
        {
            int start = _pos;

            if (_source[_pos] == '.')
                _pos++;                      // the caller guarantees a digit next
            while (_pos < _source.Length && IsDigit(_source[_pos]))
                _pos++;

            if (_pos + 1 < _source.Length && _source[_pos] == '.' && IsDigit(_source[_pos + 1]))
            {
                _pos++;
                while (_pos < _source.Length && IsDigit(_source[_pos]))
                    _pos++;
            }

            if (_pos < _source.Length && (_source[_pos] == 'e' || _source[_pos] == 'E'))
            {
                int exponent = _pos + 1;
                if (exponent < _source.Length && (_source[exponent] == '+' || _source[exponent] == '-'))
                    exponent++;
                if (exponent < _source.Length && IsDigit(_source[exponent]))
                {
                    _pos = exponent;
                    while (_pos < _source.Length && IsDigit(_source[_pos]))
                        _pos++;
                }
            }

            Emit(TokenKind.Number, start, _pos - start);
        }

        private void ScanString()
        {
            int start = _pos;
            _pos++;                          // opening quote

            while (true)
            {
                if (_pos >= _source.Length || _source[_pos] == '\n')
                    throw Error("Unterminated string literal.");
                if (_source[_pos] == '\\')
                {
                    if (_pos + 1 >= _source.Length || _source[_pos + 1] == '\n')
                        throw Error("Unterminated string literal.");
                    _pos += 2;               // keep the escape verbatim
                    continue;
                }
                if (_source[_pos] == '"')
                {
                    _pos++;
                    break;
                }
                _pos++;
            }

            Emit(TokenKind.String, start, _pos - start);
        }

        private void ScanProseWord()
        {
            int start = _pos;
            bool escaped = false;

            while (_pos < _source.Length)
            {
                char c = _source[_pos];
                if (IsHorizontalSpace(c) || c == '\n' || c == '{' || c == '}')
                    break;
                if (c == '[' && TextEffectSyntax.TryParseMarker(_source, _pos, out _, out _, out _))
                    break;               // the marker itself is emitted by ScanProseToken
                if (c == '\\' && TryMatchEscape(_pos, out int escapeLength))
                {
                    escaped = true;
                    _pos += escapeLength;
                    continue;
                }
                _pos++;
            }

            string text = _source.Substring(start, _pos - start);
            TokenKind kind = !escaped && LooksLikeNumber(text) ? TokenKind.Number : TokenKind.Identifier;
            _tokens.Add(new Token(kind, text, _line, ColumnAt(start), escaped));
        }

        private void ScanEscapedWord(bool prose)
        {
            int start = _pos;
            TryMatchEscape(_pos, out int escapeLength);
            _pos += escapeLength;

            while (_pos < _source.Length)
            {
                char c = _source[_pos];
                if (c == '\\' && TryMatchEscape(_pos, out int inner))
                {
                    _pos += inner;
                    continue;
                }
                if (prose)
                {
                    if (IsHorizontalSpace(c) || c == '\n' || c == '{' || c == '}')
                        break;
                    _pos++;
                }
                else
                {
                    if (!IsIdentifierPart(c))
                        break;
                    _pos++;
                }
            }

            Emit(TokenKind.Identifier, start, _pos - start, escaped: true);
        }

        private bool TryScanTwoCharSymbol()
        {
            char first = _source[_pos];
            char second = At(_pos + 1);
            bool matched =
                (first == '-' && second == '>') ||
                (first == '=' && second == '=') ||
                (first == '!' && second == '=') ||
                (first == '<' && second == '=') ||
                (first == '>' && second == '=');
            if (!matched)
                return false;

            Emit(TokenKind.Symbol, _pos, 2);
            _pos += 2;
            return true;
        }

        // A known escape begins at index: \#, \@, \{, \left, \right, \center or a transform keyword
        // (\at, \y, \scale, \z).
        private bool TryMatchEscape(int index, out int length)
        {
            length = 0;
            if (index < 0 || index + 1 >= _source.Length || _source[index] != '\\')
                return false;

            char next = _source[index + 1];
            if (SingleCharEscapes.IndexOf(next) >= 0)
            {
                length = 2;
                return true;
            }

            if (MatchesAt(index + 1, "left"))
            {
                length = 5;
                return true;
            }
            if (MatchesAt(index + 1, "right"))
            {
                length = 6;
                return true;
            }
            if (MatchesAt(index + 1, "center"))
            {
                length = 7;
                return true;
            }
            if (MatchesAt(index + 1, "scale"))
            {
                length = 6;
                return true;
            }
            if (MatchesAt(index + 1, "at"))
            {
                length = 3;
                return true;
            }
            if (MatchesAt(index + 1, "y"))
            {
                length = 2;
                return true;
            }
            if (MatchesAt(index + 1, "z"))
            {
                length = 2;
                return true;
            }
            return false;
        }

        private bool MatchesAt(int index, string word)
        {
            if (index + word.Length > _source.Length)
                return false;
            return string.CompareOrdinal(_source, index, word, 0, word.Length) == 0;
        }

        private bool LooksLikeNumber(string text)
        {
            int i = 0;
            bool digits = false;

            // Prose words are whitespace-delimited, so a sign is part of the word: "-5" and "-0.5"
            // are numbers, while a lone "-" or "-abc" is text. Code lexing keeps '-' a symbol
            // (ScanNumber never sees it), so unary minus in expressions still parses.
            if (i < text.Length && text[i] == '-')
                i++;

            if (i < text.Length && text[i] == '.')
                i++;
            while (i < text.Length && IsDigit(text[i]))
            {
                i++;
                digits = true;
            }
            if (!digits)
                return false;

            if (i < text.Length && text[i] == '.')
            {
                i++;
                if (i >= text.Length || !IsDigit(text[i]))
                    return false;
                while (i < text.Length && IsDigit(text[i]))
                    i++;
            }

            if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
            {
                i++;
                if (i < text.Length && (text[i] == '+' || text[i] == '-'))
                    i++;
                if (i >= text.Length || !IsDigit(text[i]))
                    return false;
                while (i < text.Length && IsDigit(text[i]))
                    i++;
            }

            return i == text.Length;
        }

        private bool CommentAllowed() =>
            _pos == _lineStart || _source[_pos - 1] == ' ' || _source[_pos - 1] == '\t';

        private void Emit(TokenKind kind, int start, int length, bool escaped = false) =>
            _tokens.Add(new Token(kind, _source.Substring(start, length), _line, ColumnAt(start), escaped));

        private int ColumnAt(int index) => index - _lineStart + 1;

        private char At(int index) =>
            index >= 0 && index < _source.Length ? _source[index] : '\0';

        private ParseException Error(string message) =>
            new ParseException(_line, string.IsNullOrEmpty(_file) ? message : _file + ": " + message);

        private static bool IsDigit(char c) => c >= '0' && c <= '9';

        private static bool IsIdentifierStart(char c) =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';

        private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || IsDigit(c);

        private static bool IsHorizontalSpace(char c) => c == ' ' || c == '\t' || c == '\r';

        private static bool IsIndent(char c) => c == ' ' || c == '\t';
    }
}
