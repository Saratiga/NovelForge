using System;
using System.Collections.Generic;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // The variables a script names in its expressions, for the tables of the Story Debugger.
    //
    // The scan walks the statement AST (DslParser) instead of matching lines with regexes, so it
    // sees every name an expression mentions and the new statement shapes: set/if/elseif/while/for,
    // choice guards and interpolation. Types come from literals (set x = 3, if x > 1.5, ...); a
    // name with no literal keeps the debugger's text field, and the first known type wins.
    public static class ScriptVariables
    {
        // Remembers the last scan, for a window that asks on every Layout.
        internal sealed class Cached
        {
            private string _source;
            private IReadOnlyList<(string Name, Type Type)> _found;

            public IReadOnlyList<(string Name, Type Type)> Find(string source)
            {
                if (_found == null || source != _source)
                {
                    _source = source;
                    _found = ScriptVariables.Find(source);
                }
                return _found;
            }
        }

        // In first-seen order. A name given literals of different types keeps the first type; a
        // name the expressions only mention waits for a literal that says what it holds. Source
        // that does not parse yet (the author is still typing) yields no names instead of failing.
        public static IReadOnlyList<(string Name, Type Type)> Find(string source)
        {
            ParsedScript parsed;
            try
            {
                parsed = new DslParser().Parse(source ?? string.Empty);
            }
            catch (ParseException)
            {
                return Array.Empty<(string, Type)>();
            }

            var collector = new Collector();
            collector.WalkBody(parsed.Statements, null);
            foreach (FunctionDefinition function in parsed.Functions.Values)
                collector.WalkFunction(function);
            return collector.Found;
        }

        private sealed class Collector
        {
            private readonly List<(string Name, Type Type)> _found = new List<(string, Type)>();
            private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);

            public IReadOnlyList<(string Name, Type Type)> Found => _found;

            public void WalkFunction(FunctionDefinition function)
            {
                // 'params' and 'local' names live in the function's own frame, not the global store
                // the debugger edits, so they are not listed.
                var excluded = new HashSet<string>(StringComparer.Ordinal);
                foreach (Statement statement in function.Body)
                {
                    if (statement is ParamsStatement parameters)
                    {
                        foreach (string name in parameters.Names)
                            excluded.Add(name);
                    }
                    else if (statement is LocalStatement locals)
                    {
                        foreach (string name in locals.Names)
                            excluded.Add(name);
                    }
                }

                WalkBody(function.Body, excluded);
            }

            public void WalkBody(IReadOnlyList<Statement> statements, HashSet<string> excluded)
            {
                if (statements == null)
                    return;
                foreach (Statement statement in statements)
                    Walk(statement, excluded);
            }

            private void Walk(Statement statement, HashSet<string> excluded)
            {
                switch (statement)
                {
                    case SetStatement set:
                        Add(set.Target.Name, TypeOfExpression(set.Value), excluded);
                        WalkExpression(set.Value, excluded);
                        break;

                    case IfStatement conditional:
                        WalkCondition(conditional.Condition, excluded);
                        WalkBody(conditional.Then, excluded);
                        foreach ((IExpression condition, IReadOnlyList<Statement> body) in conditional.ElseIfs)
                        {
                            WalkCondition(condition, excluded);
                            WalkBody(body, excluded);
                        }
                        WalkBody(conditional.ElseBody, excluded);
                        break;

                    case WhileStatement loop:
                        WalkCondition(loop.Condition, excluded);
                        WalkBody(loop.Body, excluded);
                        break;

                    case ForStatement loop:
                        // The element type is not in the iterable expression, so the loop variable
                        // starts untyped; a literal later in the body can still give it a type.
                        Add(loop.Var, typeof(object), excluded);
                        WalkExpression(loop.Iterable, excluded);
                        WalkBody(loop.Body, excluded);
                        break;

                    case ExprStatement expression:
                        WalkExpression(expression.Expr, excluded);
                        break;

                    case ReturnStatement returnStatement:
                        if (returnStatement.Value != null)
                            WalkExpression(returnStatement.Value, excluded);
                        break;

                    case JumpStatement jump:
                        foreach (IExpression argument in jump.Args)
                            WalkExpression(argument, excluded);
                        break;

                    case SayStatement say:
                        WalkTemplate(say.Text, excluded);
                        break;

                    case ChoiceStatement choice:
                        foreach (ChoiceOptionStatement option in choice.Options)
                        {
                            if (option.Condition != null)
                                WalkCondition(option.Condition, excluded);
                            WalkTemplate(option.Text, excluded);
                        }
                        break;
                }
            }

            private void WalkCondition(IExpression condition, HashSet<string> excluded)
            {
                WalkExpression(condition, excluded);
                InferComparisonTypes(condition, excluded);
            }

            // "if count > 3" says count is a number, "if name == \"Vera\"" says a string: the
            // literal on one side of a comparison types the variable on the other.
            private void InferComparisonTypes(IExpression expression, HashSet<string> excluded)
            {
                if (!(expression is BinaryExpression binary))
                {
                    if (expression is UnaryExpression unary)
                        InferComparisonTypes(unary.Operand, excluded);
                    return;
                }

                if (IsComparison(binary.Op))
                {
                    Type type = LiteralType(binary.Right) ?? LiteralType(binary.Left);
                    if (type != null)
                    {
                        if (binary.Left is VariableExpression left)
                            Add(left.Name, type, excluded);
                        if (binary.Right is VariableExpression right)
                            Add(right.Name, type, excluded);
                    }
                }

                InferComparisonTypes(binary.Left, excluded);
                InferComparisonTypes(binary.Right, excluded);
            }

            private void WalkTemplate(TextTemplate template, HashSet<string> excluded)
            {
                if (template == null)
                    return;
                foreach (object part in template.Parts)
                {
                    if (part is IExpression expression)
                        WalkExpression(expression, excluded);
                }
            }

            private void WalkExpression(IExpression expression, HashSet<string> excluded)
            {
                switch (expression)
                {
                    case VariableExpression variable:
                        Add(variable.Name, typeof(object), excluded);
                        break;

                    case UnaryExpression unary:
                        WalkExpression(unary.Operand, excluded);
                        break;

                    case BinaryExpression binary:
                        WalkExpression(binary.Left, excluded);
                        WalkExpression(binary.Right, excluded);
                        break;

                    case IndexExpression index:
                        WalkExpression(index.Target, excluded);
                        WalkExpression(index.Index, excluded);
                        break;

                    case MemberExpression member:
                        WalkExpression(member.Target, excluded);
                        break;

                    case CallExpression call:
                        if (call.Target is IExpression receiver)
                            WalkExpression(receiver, excluded);
                        foreach (IExpression argument in call.Args)
                            WalkExpression(argument, excluded);
                        break;

                    case ListLiteralExpression list:
                        foreach (IExpression item in list.Items)
                            WalkExpression(item, excluded);
                        break;

                    case MapLiteralExpression map:
                        foreach ((string _, IExpression value) in map.Entries)
                            WalkExpression(value, excluded);
                        break;
                }
            }

            private void Add(string name, Type type, HashSet<string> excluded)
            {
                if (name == null || (excluded != null && excluded.Contains(name)))
                    return;

                if (_index.TryGetValue(name, out int existing))
                {
                    // A literal seen after a bare mention fills the type in; the first real type wins.
                    if (_found[existing].Type == typeof(object) && type != typeof(object))
                        _found[existing] = (name, type);
                    return;
                }

                _index[name] = _found.Count;
                _found.Add((name, type));
            }
        }

        private static bool IsComparison(BinaryOp op) => op is BinaryOp.Equal or BinaryOp.NotEqual
            or BinaryOp.Less or BinaryOp.LessOrEqual or BinaryOp.Greater or BinaryOp.GreaterOrEqual;

        private static Type LiteralType(IExpression expression) => expression switch
        {
            LiteralExpression literal => TypeOfLiteral(literal.Value),
            UnaryExpression unary when unary.Op == UnaryOp.Negate => LiteralType(unary.Operand),
            _ => null,
        };

        private static Type TypeOfExpression(IExpression expression) => expression switch
        {
            LiteralExpression literal => TypeOfLiteral(literal.Value),
            UnaryExpression unary when unary.Op == UnaryOp.Negate => TypeOfExpression(unary.Operand),
            ListLiteralExpression _ => typeof(List<object>),
            MapLiteralExpression _ => typeof(Dictionary<string, object>),
            _ => typeof(object),
        };

        // The debugger edits numbers as int/float fields and everything else as text, so the one
        // language number type is split back into the field kinds it knows.
        private static Type TypeOfLiteral(object value) => value switch
        {
            bool _ => typeof(bool),
            string _ => typeof(string),
            double number when !double.IsNaN(number) && !double.IsInfinity(number)
                && number == Math.Truncate(number) => typeof(int),
            double _ => typeof(float),
            List<object> _ => typeof(List<object>),
            Dictionary<string, object> _ => typeof(Dictionary<string, object>),
            _ => typeof(object),
        };
    }
}
