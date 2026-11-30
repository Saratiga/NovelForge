using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // --- Assignment -------------------------------------------------------------------------

    public enum AssignOp
    {
        Assign,
        Add,
        Subtract,
        Multiply,
        Divide,
        Modulo
    }

    // The target of a 'set': a name plus a static path of member keys (string) and indexes (int).
    public sealed class LValue
    {
        public string Name { get; }
        public IReadOnlyList<object> Path { get; }

        public LValue(string name, IReadOnlyList<object> path = null)
        {
            Name = name;
            Path = path ?? new List<object>();
        }
    }

    // --- Statements -------------------------------------------------------------------------

    public abstract class Statement
    {
        public SourceRef Source;
    }

    public sealed class LabelStatement : Statement
    {
        public string Name { get; }

        public LabelStatement(string name) => Name = name;
    }

    public sealed class EndStatement : Statement
    {
        public string Ending { get; }

        public EndStatement(string ending) => Ending = ending;
    }

    public sealed class JumpStatement : Statement
    {
        public string Label { get; }
        public bool IsGosub { get; }
        public IReadOnlyList<IExpression> Args { get; }

        public JumpStatement(string label, bool isGosub, IReadOnlyList<IExpression> args)
        {
            Label = label;
            IsGosub = isGosub;
            Args = args ?? new List<IExpression>();
        }
    }

    public sealed class ReturnStatement : Statement
    {
        public IExpression Value { get; }

        public ReturnStatement(IExpression value) => Value = value;
    }

    public sealed class SetStatement : Statement
    {
        public LValue Target { get; }
        public AssignOp Op { get; }
        public IExpression Value { get; }

        public SetStatement(LValue target, AssignOp op, IExpression value)
        {
            Target = target;
            Op = op;
            Value = value;
        }
    }

    public sealed class IfStatement : Statement
    {
        public IExpression Condition { get; }
        public IReadOnlyList<Statement> Then { get; }
        public IReadOnlyList<(IExpression condition, IReadOnlyList<Statement> body)> ElseIfs { get; }
        public IReadOnlyList<Statement> ElseBody { get; }

        public IfStatement(
            IExpression condition,
            IReadOnlyList<Statement> then,
            IReadOnlyList<(IExpression, IReadOnlyList<Statement>)> elseIfs,
            IReadOnlyList<Statement> elseBody)
        {
            Condition = condition;
            Then = then;
            ElseIfs = elseIfs;
            ElseBody = elseBody;
        }

        // Source locations of the block keywords, filled in by the parser so the compiler can give
        // the jumps it synthesises a faithful source line (for LineOf and SegmentHash).
        public IReadOnlyList<SourceRef> ElseIfSources = Array.Empty<SourceRef>();
        public SourceRef ElseSource;
        public SourceRef EndSource;
    }

    public sealed class WhileStatement : Statement
    {
        public IExpression Condition { get; }
        public IReadOnlyList<Statement> Body { get; }

        public WhileStatement(IExpression condition, IReadOnlyList<Statement> body)
        {
            Condition = condition;
            Body = body;
        }

        public SourceRef EndSource;
    }

    public sealed class ForStatement : Statement
    {
        public string Var { get; }
        public IExpression Iterable { get; }
        public IReadOnlyList<Statement> Body { get; }

        public ForStatement(string var, IExpression iterable, IReadOnlyList<Statement> body)
        {
            Var = var;
            Iterable = iterable;
            Body = body;
        }

        public SourceRef EndSource;
    }

    public sealed class BreakStatement : Statement
    {
    }

    public sealed class ContinueStatement : Statement
    {
    }

    public sealed class SayStatement : Statement
    {
        public string CharacterId { get; }
        public TextTemplate Text { get; }
        public string Emotion { get; }
        // The trailing transform tags (a preset word counts as one), null when the line has none.
        public ActorPlacement Placement { get; }
        public string LineId { get; }

        public SayStatement(string characterId, TextTemplate text, string emotion, ActorPlacement placement, string lineId)
        {
            CharacterId = characterId;
            Text = text;
            Emotion = emotion;
            Placement = placement;
            LineId = lineId;
        }
    }

    public sealed class ChoiceStatement : Statement
    {
        public IReadOnlyList<ChoiceOptionStatement> Options { get; }

        public ChoiceStatement(IReadOnlyList<ChoiceOptionStatement> options) => Options = options;
    }

    public sealed class ChoiceOptionStatement
    {
        public TextTemplate Text { get; }
        public string LineId { get; }
        public IExpression Condition { get; }
        public string TargetLabel { get; }

        public ChoiceOptionStatement(TextTemplate text, string lineId, IExpression condition, string targetLabel)
        {
            Text = text;
            LineId = lineId;
            Condition = condition;
            TargetLabel = targetLabel;
        }

        // The option's own source line (the compiler reports it as its localization-id line).
        public SourceRef Source;
    }

    public sealed class LocalStatement : Statement
    {
        public IReadOnlyList<string> Names { get; }

        public LocalStatement(IReadOnlyList<string> names) => Names = names;
    }

    public sealed class ParamsStatement : Statement
    {
        public IReadOnlyList<string> Names { get; }

        public ParamsStatement(IReadOnlyList<string> names) => Names = names;
    }

    public sealed class ExprStatement : Statement
    {
        public IExpression Expr { get; }

        public ExprStatement(IExpression expr) => Expr = expr;
    }

    public sealed class CommandStatement : Statement
    {
        public string Name { get; }
        public string RawArgs { get; }

        public CommandStatement(string name, string rawArgs)
        {
            Name = name;
            RawArgs = rawArgs ?? string.Empty;
        }
    }

    public sealed class IncludeStatement : Statement
    {
        public string Path { get; }

        public IncludeStatement(string path) => Path = path;
    }
}
