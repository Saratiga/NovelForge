using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Synchronous interpreter for user-defined functions (spec §4.3).
    ///
    /// A call pushes a fresh local frame for the parameters and <c>local</c> names, runs the
    /// function's pure statements (<c>set</c>/<c>if</c>/<c>while</c>/<c>for</c>/<c>break</c>/
    /// <c>continue</c>/<c>return</c>/<c>local</c>/expression statements) and returns the
    /// <c>return</c>ed value, or <c>null</c> when the body falls off the end. Because
    /// <see cref="DslParser"/> rejects impure statements in a function body, nothing here needs
    /// a pointer, a presenter or a coroutine.
    ///
    /// Writes go to a declared local (a parameter or a <c>local</c> name) and to the globals
    /// otherwise, exactly like <see cref="EvalContext.SetVariable"/>.
    /// </summary>
    public static class ScriptFunctionEvaluator
    {
        /// <summary>Maximum number of nested script-function calls.</summary>
        public const int MaxDepth = 64;

        // The call depth of the current thread: recursion happens through CallExpression, which
        // has no way to pass a depth down, so it is ambient. One thread runs a story at a time.
        [ThreadStatic] private static int _depth;

        public static object Evaluate(FunctionDefinition fn, object[] args, EvalContext ctx)
        {
            if (fn == null)
                throw new ArgumentNullException(nameof(fn));
            if (ctx == null)
                throw new ArgumentNullException(nameof(ctx));

            if (_depth >= MaxDepth)
                throw new EvaluationException(
                    $"Function '{fn.Name}' recursed deeper than {MaxDepth} calls.");

            args = args ?? Array.Empty<object>();

            _depth++;
            ctx.Scopes.Push();
            try
            {
                BindParameters(fn, args, ctx);

                // Inside its own body a function is always callable by name, which makes direct
                // recursion work even when the caller kept no function registry (tests, tools).
                EvalContext body = WithFunctionRegistry(fn, ctx);

                object result = null;
                ExecuteList(fn.Body, body, ref result);
                return result;
            }
            finally
            {
                ctx.Scopes.Pop();
                _depth--;
            }
        }

        private static void BindParameters(FunctionDefinition fn, object[] args, EvalContext ctx)
        {
            if (fn.Params == null)
                return;

            for (int i = 0; i < fn.Params.Count; i++)
            {
                // A missing argument reads as null, like an unset variable.
                ctx.Scopes.Declare(fn.Params[i]);
                ctx.Scopes.Set(fn.Params[i], i < args.Length ? args[i] : null);
            }
        }

        private static EvalContext WithFunctionRegistry(FunctionDefinition fn, EvalContext ctx)
        {
            if (string.IsNullOrEmpty(fn.Name))
                return ctx;
            if (ctx.Functions != null && ctx.Functions.ContainsKey(fn.Name))
                return ctx;

            var registry = new Dictionary<string, FunctionDefinition>(StringComparer.Ordinal);
            if (ctx.Functions != null)
            {
                foreach (KeyValuePair<string, FunctionDefinition> pair in ctx.Functions)
                    registry[pair.Key] = pair.Value;
            }
            registry[fn.Name] = fn;
            return new EvalContext(ctx.Globals, ctx.Scopes, registry);
        }

        // --- Statement execution ---------------------------------------------------------------

        private enum Flow
        {
            Normal,
            Break,
            Continue,
            Return
        }

        private static Flow ExecuteList(IReadOnlyList<Statement> statements, EvalContext ctx, ref object returnValue)
        {
            if (statements == null)
                return Flow.Normal;

            foreach (Statement statement in statements)
            {
                Flow flow = Execute(statement, ctx, ref returnValue);
                if (flow != Flow.Normal)
                    return flow;
            }
            return Flow.Normal;
        }

        private static Flow Execute(Statement statement, EvalContext ctx, ref object returnValue)
        {
            switch (statement)
            {
                case null:
                    return Flow.Normal;

                case LocalStatement local:
                    foreach (string name in local.Names)
                        ctx.Scopes.Declare(name);
                    return Flow.Normal;

                case SetStatement set:
                    ExecuteSet(set, ctx);
                    return Flow.Normal;

                case ExprStatement expression:
                    expression.Expr.Evaluate(ctx);
                    return Flow.Normal;

                case IfStatement conditional:
                    return ExecuteIf(conditional, ctx, ref returnValue);

                case WhileStatement loop:
                    return ExecuteWhile(loop, ctx, ref returnValue);

                case ForStatement loop:
                    return ExecuteFor(loop, ctx, ref returnValue);

                case BreakStatement _:
                    return Flow.Break;

                case ContinueStatement _:
                    return Flow.Continue;

                case ReturnStatement returned:
                    returnValue = returned.Value != null ? returned.Value.Evaluate(ctx) : null;
                    return Flow.Return;

                default:
                    // The parser rejects impure statements in a function body; this is a guard for
                    // hand-built definitions.
                    throw new EvaluationException(
                        $"Statement '{statement.GetType().Name}' cannot run inside a function; functions must be pure.");
            }
        }

        private static Flow ExecuteIf(IfStatement statement, EvalContext ctx, ref object returnValue)
        {
            if (ValueOps.AsBool(statement.Condition.Evaluate(ctx)))
                return ExecuteList(statement.Then, ctx, ref returnValue);

            if (statement.ElseIfs != null)
            {
                foreach ((IExpression condition, IReadOnlyList<Statement> body) branch in statement.ElseIfs)
                {
                    if (ValueOps.AsBool(branch.condition.Evaluate(ctx)))
                        return ExecuteList(branch.body, ctx, ref returnValue);
                }
            }

            return ExecuteList(statement.ElseBody, ctx, ref returnValue);
        }

        private static Flow ExecuteWhile(WhileStatement statement, EvalContext ctx, ref object returnValue)
        {
            // The author is responsible for termination; a hanging loop is a script bug, not a
            // reason for the runtime to guess a step limit.
            while (ValueOps.AsBool(statement.Condition.Evaluate(ctx)))
            {
                Flow flow = ExecuteList(statement.Body, ctx, ref returnValue);
                if (flow == Flow.Break)
                    break;
                if (flow == Flow.Return)
                    return Flow.Return;
            }
            return Flow.Normal;
        }

        private static Flow ExecuteFor(ForStatement statement, EvalContext ctx, ref object returnValue)
        {
            object iterable = statement.Iterable.Evaluate(ctx);
            if (!(iterable is List<object> items))
                throw new EvaluationException(
                    $"'for {statement.Var} in ...' needs a list, got {TypeName(iterable)}.");

            foreach (object item in items)
            {
                if (!ctx.Scopes.IsDeclared(statement.Var))
                    ctx.Scopes.Declare(statement.Var);
                ctx.Scopes.Set(statement.Var, item);

                Flow flow = ExecuteList(statement.Body, ctx, ref returnValue);
                if (flow == Flow.Break)
                    break;
                if (flow == Flow.Return)
                    return Flow.Return;
            }
            return Flow.Normal;
        }

        // --- 'set' -----------------------------------------------------------------------------

        private static void ExecuteSet(SetStatement statement, EvalContext ctx)
        {
            LValue target = statement.Target;

            object current = statement.Op == AssignOp.Assign ? null : ReadTarget(target, ctx);
            object value = Apply(statement.Op, current, statement.Value.Evaluate(ctx));

            if (target.Path == null || target.Path.Count == 0)
            {
                ctx.SetVariable(target.Name, value);
                return;
            }

            object container = ctx.GetVariable(target.Name);
            if (container == null)
                throw new EvaluationException($"Cannot assign into '{target.Name}' because it is null.");

            for (int i = 0; i < target.Path.Count - 1; i++)
            {
                container = Step(container, target.Path[i]);
                if (container == null)
                    throw new EvaluationException($"Cannot assign into '{target.Name}' because a part of the path is null.");
            }
            AssignLeaf(container, target.Path[target.Path.Count - 1], value);
        }

        private static object ReadTarget(LValue target, EvalContext ctx)
        {
            object value = ctx.GetVariable(target.Name);
            if (target.Path != null)
            {
                foreach (object step in target.Path)
                    value = Step(value, step);
            }
            return value;
        }

        private static object Step(object container, object step)
        {
            switch (step)
            {
                case string key when container is Dictionary<string, object> map:
                    return map.TryGetValue(key, out object member) ? member : null;

                case int index when container is List<object> list:
                    if (index < 0 || index >= list.Count)
                        throw new EvaluationException($"List index {index} is out of range (0..{list.Count - 1}).");
                    return list[index];

                case null:
                    throw new EvaluationException("Cannot index a null value.");

                default:
                    throw new EvaluationException(
                        $"Cannot index {TypeName(container)} with {TypeName(step)}.");
            }
        }

        private static void AssignLeaf(object container, object step, object value)
        {
            switch (step)
            {
                case string key when container is Dictionary<string, object> map:
                    map[key] = value;
                    return;

                case int index when container is List<object> list:
                    if (index < 0 || index >= list.Count)
                        throw new EvaluationException($"List index {index} is out of range (0..{list.Count - 1}).");
                    list[index] = value;
                    return;

                case null:
                    throw new EvaluationException("Cannot assign through a null path step.");

                default:
                    throw new EvaluationException(
                        $"Cannot assign into {TypeName(container)} with {TypeName(step)}.");
            }
        }

        private static object Apply(AssignOp op, object current, object value)
        {
            switch (op)
            {
                case AssignOp.Assign: return value;
                case AssignOp.Add: return ValueOps.Add(current, value);
                case AssignOp.Subtract: return ValueOps.Subtract(current, value);
                case AssignOp.Multiply: return ValueOps.Multiply(current, value);
                case AssignOp.Divide: return ValueOps.Divide(current, value);
                case AssignOp.Modulo: return ValueOps.Modulo(current, value);
                default: throw new EvaluationException($"Unhandled assignment operator '{op}'.");
            }
        }

        private static string TypeName(object value) => value == null ? "null" : value.GetType().Name;
    }
}
