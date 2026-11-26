using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Pratt (precedence-climbing) parser for the DSL expression grammar (spec §3.3).
    ///
    /// Precedence, loosest first: or, and, equality (== !=), relational (&lt; &lt;= &gt; &gt;=),
    /// additive (+ -), multiplicative (* / %), prefix '-', postfix index/member/call.
    /// Prefix 'not' binds looser than every comparison but tighter than 'and', so
    /// "not a == 1" means "not (a == 1)".
    ///
    /// The parser consumes the lexer's token list: newlines are trivia and the input must end
    /// with Eof (an Eof is appended when the list has none). Malformed input raises ParseException.
    /// </summary>
    public class ExpressionParser
    {
        private const int OrPrecedence = 1;
        private const int AndPrecedence = 2;
        private const int EqualityPrecedence = 3;
        private const int RelationalPrecedence = 4;
        private const int AdditivePrecedence = 5;
        private const int MultiplicativePrecedence = 6;
        private const int NegatePrecedence = 7;

        // 'not' takes a whole comparison as its operand, so its binding power equals equality's:
        // "not a == 1" is "not (a == 1)" while "not a and b" is "(not a) and b".
        private const int NotPrecedence = EqualityPrecedence;

        private const int LowestPrecedence = 0;

        private List<Token> _tokens;
        private int _pos;

        public IExpression Parse(List<Token> tokens)
        {
            if (tokens == null)
                throw new ArgumentNullException(nameof(tokens));

            // Newlines only separate statements; inside an expression they are whitespace.
            _tokens = new List<Token>(tokens.Count + 1);
            foreach (Token token in tokens)
            {
                if (token.Kind != TokenKind.Newline)
                    _tokens.Add(token);
            }
            if (_tokens.Count == 0 || _tokens[_tokens.Count - 1].Kind != TokenKind.Eof)
            {
                int line = _tokens.Count == 0 ? 1 : _tokens[_tokens.Count - 1].Line;
                _tokens.Add(new Token(TokenKind.Eof, string.Empty, line, 1));
            }

            _pos = 0;
            IExpression expression = ParseExpression(LowestPrecedence);

            if (Current.Kind != TokenKind.Eof)
                throw Error(Current, $"Unexpected '{Current.Text}' after expression.");

            return expression;
        }

        // --- Grammar ---------------------------------------------------------------------------

        private IExpression ParseExpression(int minPrecedence)
        {
            IExpression left = ParsePrefix();

            while (TryPeekBinaryOperator(out BinaryOp op))
            {
                int precedence = PrecedenceOf(op);
                if (precedence < minPrecedence)
                    break;

                Advance();
                // Left-associative: the right operand must bind tighter than this operator.
                IExpression right = ParseExpression(precedence + 1);
                left = new BinaryExpression(op, left, right);
            }

            return left;
        }

        private IExpression ParsePrefix()
        {
            Token token = Current;

            if (token.Kind == TokenKind.Symbol && token.Text == "-")
            {
                Advance();
                return new UnaryExpression(UnaryOp.Negate, ParseExpression(NegatePrecedence));
            }

            if (token.Kind == TokenKind.Identifier && token.Text == "not")
            {
                Advance();
                return new UnaryExpression(UnaryOp.Not, ParseExpression(NotPrecedence));
            }

            return ParsePostfix(ParsePrimary());
        }

        private IExpression ParsePrimary()
        {
            Token token = Current;

            switch (token.Kind)
            {
                case TokenKind.Number:
                    Advance();
                    return new LiteralExpression(ParseNumber(token));

                case TokenKind.String:
                    Advance();
                    return new LiteralExpression(UnescapeString(token.Text));

                case TokenKind.Identifier:
                    Advance();
                    switch (token.Text)
                    {
                        case "true":
                            return new LiteralExpression(true);
                        case "false":
                            return new LiteralExpression(false);
                        case "null":
                            return new LiteralExpression(null);
                        default:
                            return new VariableExpression(token.Text);
                    }

                case TokenKind.Symbol:
                    if (token.Text == "(")
                    {
                        Advance();
                        IExpression inner = ParseExpression(LowestPrecedence);
                        Expect(")");
                        return inner;
                    }
                    if (token.Text == "[")
                        return ParseListLiteral();
                    if (token.Text == "{")
                        return ParseMapLiteral();
                    break;

                case TokenKind.Eof:
                    throw Error(token, "Expected an expression.");
            }

            throw Error(token, $"Unexpected '{token.Text}' where an expression was expected.");
        }

        private IExpression ParsePostfix(IExpression target)
        {
            while (Current.Kind == TokenKind.Symbol)
            {
                switch (Current.Text)
                {
                    case "[":
                    {
                        Advance();
                        IExpression index = ParseExpression(LowestPrecedence);
                        Expect("]");
                        target = new IndexExpression(target, index);
                        break;
                    }

                    case ".":
                    {
                        Advance();
                        Token member = Current;
                        if (member.Kind != TokenKind.Identifier)
                            throw Error(member, "Expected a member name after '.'.");
                        Advance();
                        target = new MemberExpression(target, member.Text);
                        break;
                    }

                    case "(":
                    {
                        Token call = Current;
                        Advance();
                        IReadOnlyList<IExpression> args = ParseArguments();
                        target = MakeCall(target, args, call.Line);
                        break;
                    }

                    default:
                        return target;
                }
            }

            return target;
        }

        private IExpression ParseListLiteral()
        {
            Advance();   // '['

            var items = new List<IExpression>();
            if (TryConsumeSymbol("]"))
                return new ListLiteralExpression(items);

            while (true)
            {
                items.Add(ParseExpression(LowestPrecedence));
                if (TryConsumeSymbol(","))
                    continue;
                Expect("]");
                return new ListLiteralExpression(items);
            }
        }

        private IExpression ParseMapLiteral()
        {
            Advance();   // '{'

            var entries = new List<(string key, IExpression value)>();
            if (TryConsumeSymbol("}"))
                return new MapLiteralExpression(entries);

            while (true)
            {
                Token key = Current;
                string name;
                if (key.Kind == TokenKind.Identifier)
                    name = key.Text;
                else if (key.Kind == TokenKind.String)
                    name = UnescapeString(key.Text);
                else
                    throw Error(key, "Expected a map key (identifier or string).");
                Advance();

                if (!TryConsumeSymbol(":"))
                    throw Error(Current, "Expected ':' after a map key.");

                entries.Add((name, ParseExpression(LowestPrecedence)));

                if (TryConsumeSymbol(","))
                    continue;
                Expect("}");
                return new MapLiteralExpression(entries);
            }
        }

        private IReadOnlyList<IExpression> ParseArguments()
        {
            var args = new List<IExpression>();
            if (TryConsumeSymbol(")"))
                return args;

            while (true)
            {
                args.Add(ParseExpression(LowestPrecedence));
                if (TryConsumeSymbol(","))
                    continue;
                Expect(")");
                return args;
            }
        }

        // A plain name is a function call; "receiver.name(args)" keeps the receiver as the target.
        private IExpression MakeCall(IExpression callee, IReadOnlyList<IExpression> args, int line)
        {
            if (callee is VariableExpression variable)
                return new CallExpression(variable.Name, args, null);

            if (callee is MemberExpression member)
                return new CallExpression(member.Member, args, member.Target);

            throw new ParseException(line, "Only a function name or a member can be called.");
        }

        // --- Operators -------------------------------------------------------------------------

        private bool TryPeekBinaryOperator(out BinaryOp op)
        {
            Token token = Current;

            if (token.Kind == TokenKind.Symbol)
            {
                switch (token.Text)
                {
                    case "+": op = BinaryOp.Add; return true;
                    case "-": op = BinaryOp.Subtract; return true;
                    case "*": op = BinaryOp.Multiply; return true;
                    case "/": op = BinaryOp.Divide; return true;
                    case "%": op = BinaryOp.Modulo; return true;
                    case "==": op = BinaryOp.Equal; return true;
                    case "!=": op = BinaryOp.NotEqual; return true;
                    case "<": op = BinaryOp.Less; return true;
                    case "<=": op = BinaryOp.LessOrEqual; return true;
                    case ">": op = BinaryOp.Greater; return true;
                    case ">=": op = BinaryOp.GreaterOrEqual; return true;
                }
            }
            else if (token.Kind == TokenKind.Identifier)
            {
                switch (token.Text)
                {
                    case "and": op = BinaryOp.And; return true;
                    case "or": op = BinaryOp.Or; return true;
                }
            }

            op = default;
            return false;
        }

        private static int PrecedenceOf(BinaryOp op)
        {
            switch (op)
            {
                case BinaryOp.Or:
                    return OrPrecedence;
                case BinaryOp.And:
                    return AndPrecedence;
                case BinaryOp.Equal:
                case BinaryOp.NotEqual:
                    return EqualityPrecedence;
                case BinaryOp.Less:
                case BinaryOp.LessOrEqual:
                case BinaryOp.Greater:
                case BinaryOp.GreaterOrEqual:
                    return RelationalPrecedence;
                case BinaryOp.Add:
                case BinaryOp.Subtract:
                    return AdditivePrecedence;
                case BinaryOp.Multiply:
                case BinaryOp.Divide:
                case BinaryOp.Modulo:
                    return MultiplicativePrecedence;
                default:
                    throw new ArgumentOutOfRangeException(nameof(op), op, "Unhandled binary operator.");
            }
        }

        // --- Lexeme helpers --------------------------------------------------------------------

        private static double ParseNumber(Token token)
        {
            if (!double.TryParse(token.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                throw Error(token, $"Invalid number '{token.Text}'.");
            return value;
        }

        // Strips the surrounding quotes and resolves \" \\ \n \t; unknown escapes stay verbatim.
        private static string UnescapeString(string quoted)
        {
            var text = new StringBuilder(quoted.Length);
            int end = quoted.Length - 1;

            for (int i = 1; i < end; i++)
            {
                char c = quoted[i];
                if (c != '\\' || i + 1 >= end)
                {
                    text.Append(c);
                    continue;
                }

                char escaped = quoted[++i];
                switch (escaped)
                {
                    case 'n':
                        text.Append('\n');
                        break;
                    case 't':
                        text.Append('\t');
                        break;
                    case '\\':
                        text.Append('\\');
                        break;
                    case '"':
                        text.Append('"');
                        break;
                    default:
                        text.Append('\\').Append(escaped);
                        break;
                }
            }

            return text.ToString();
        }

        // --- Token cursor ----------------------------------------------------------------------

        private Token Current => _tokens[_pos];

        private void Advance()
        {
            if (_pos < _tokens.Count - 1)
                _pos++;
        }

        private bool TryConsumeSymbol(string symbol)
        {
            if (Current.Kind != TokenKind.Symbol || Current.Text != symbol)
                return false;
            Advance();
            return true;
        }

        private void Expect(string symbol)
        {
            if (!TryConsumeSymbol(symbol))
                throw Error(Current, $"Expected '{symbol}'.");
        }

        private static ParseException Error(Token token, string message) => new ParseException(token.Line, message);
    }
}
