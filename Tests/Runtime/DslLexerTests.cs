using NUnit.Framework;
using NovelForge.Runtime;
using System.Linq;

public class DslLexerTests
{
    private static string[] Texts(System.Collections.Generic.List<Token> tokens) =>
        tokens.Where(t => t.Kind != TokenKind.Eof && t.Kind != TokenKind.Newline).Select(t => t.Text).ToArray();

    [Test]
    public void InlineComment_AfterSpace_IsDropped() =>
        Assert.That(Texts(new DslLexer("set x = 1 // note").Tokenize()),
            Is.EqualTo(new[] { "set", "x", "=", "1" }));

    [Test]
    public void Url_DoubleSlash_IsNotComment() =>
        Assert.That(Texts(new DslLexer("> see https://x.io").Tokenize()),
            Is.EqualTo(new[] { ">", "see", "https://x.io" }));

    [Test]
    public void Interpolation_BracePair_IsSplit() =>
        Assert.That(new DslLexer("> Hi {name}!").Tokenize().Any(t => t.Kind == TokenKind.InterpolationStart), Is.True);

    [Test]
    public void Number_Exponent_Lexes() =>
        Assert.That(Texts(new DslLexer("set x = 1e3").Tokenize()), Is.EqualTo(new[] { "set", "x", "=", "1e3" }));

    [Test]
    public void EscapedHash_IsText() =>
        Assert.That(Texts(new DslLexer("> call \\#42").Tokenize()), Is.EqualTo(new[] { ">", "call", "\\#42" }));

    [TestCase("-5")]
    [TestCase("-0.5")]
    public void SignedNumber_InProse_LexesAsNumber(string word) =>
        Assert.That(new DslLexer($"> {word}").Tokenize().Single(t => t.Kind == TokenKind.Number).Text, Is.EqualTo(word));

    [TestCase("-")]
    [TestCase("-abc")]
    public void LoneMinusOrSignedWord_InProse_StaysText(string word) =>
        Assert.That(new DslLexer($"> {word}").Tokenize().Any(t => t.Kind == TokenKind.Number), Is.False);

    [Test]
    public void String_Escapes_AreKept() =>
        Assert.That(new DslLexer("\"a\\\"b\"").Tokenize().First(t => t.Kind == TokenKind.String).Text, Is.EqualTo("\"a\\\"b\""));

    // --- Coverage of the remaining lexical rules from the brief -------------------------------

    [TestCase("123")]
    [TestCase("1.5")]
    [TestCase(".5")]
    public void Number_Forms_Lex(string literal) =>
        Assert.That(Texts(new DslLexer($"set x = {literal}").Tokenize()), Is.EqualTo(new[] { "set", "x", "=", literal }));

    [Test]
    public void Symbols_MultiChar_AreSingleTokens() =>
        Assert.That(Texts(new DslLexer("a >= b -> c").Tokenize()), Is.EqualTo(new[] { "a", ">=", "b", "->", "c" }));

    [Test]
    public void Comment_AtLineStart_IsDropped() =>
        Assert.That(Texts(new DslLexer("// note\nset x = 1").Tokenize()), Is.EqualTo(new[] { "set", "x", "=", "1" }));

    [Test]
    public void Escape_Word_IsMarkedAndKeptVerbatim()
    {
        var token = new DslLexer("> go \\left").Tokenize().Single(t => t.Kind == TokenKind.Identifier && t.Escaped);

        Assert.That(token.Text, Is.EqualTo("\\left"));
    }

    [Test]
    public void EscapedBrace_IsNotInterpolation() =>
        Assert.That(new DslLexer("> a \\{b}").Tokenize().Any(t => t.Kind == TokenKind.InterpolationStart), Is.False);

    [Test]
    public void Tokens_CarryOneBasedLineAndColumn()
    {
        var tokens = new DslLexer("a\n b").Tokenize();

        Assert.That(tokens[0].Line, Is.EqualTo(1));
        Assert.That(tokens[0].Column, Is.EqualTo(1));
        Assert.That(tokens[1].Kind, Is.EqualTo(TokenKind.Newline));
        Assert.That(tokens[2].Line, Is.EqualTo(2));
        Assert.That(tokens[2].Column, Is.EqualTo(2));
        Assert.That(tokens.Last().Kind, Is.EqualTo(TokenKind.Eof));
    }

    [Test]
    public void UnterminatedString_ThrowsParseException() =>
        Assert.Throws<ParseException>(() => new DslLexer("\"oops").Tokenize());
}
