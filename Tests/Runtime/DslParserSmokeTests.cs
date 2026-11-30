using NUnit.Framework;
using NovelForge.Runtime;

// Regression coverage for the statement forms that DslParserTests does not exercise:
// loops, functions, labels/jumps/gosub, return rules, compound assignments, l-values,
// local/params, includes, narration, generic commands, call statements, choice options,
// dialogue tags and the error paths. All tests assert on the parsed AST; nothing evaluates.
public class DslParserSmokeTests
{
    private static ParsedScript Parse(string s) => new DslParser().Parse(s, "test.nfscript");

    // --- Loops -----------------------------------------------------------------------------

    [Test]
    public void For_Body_CollectsBreakAndContinue()
    {
        var loop = (ForStatement)Parse("for i in items\nbreak\ncontinue\nendfor").Statements[0];

        Assert.That(loop.Var, Is.EqualTo("i"));
        Assert.That(loop.Iterable, Is.InstanceOf<VariableExpression>());
        Assert.That(loop.Body.Count, Is.EqualTo(2));
        Assert.That(loop.Body[0], Is.InstanceOf<BreakStatement>());
        Assert.That(loop.Body[1], Is.InstanceOf<ContinueStatement>());
    }

    // --- Functions -------------------------------------------------------------------------

    [Test]
    public void Function_Declaration_IsCollectedNotEmitted()
    {
        var script = Parse("function add(a, b)\nreturn a + b\nendfunction\nend");

        Assert.That(script.Statements.Count, Is.EqualTo(1));
        Assert.That(script.Statements[0], Is.InstanceOf<EndStatement>());

        Assert.That(script.Functions.ContainsKey("add"), Is.True);
        var function = script.Functions["add"];
        Assert.That(function.Name, Is.EqualTo("add"));
        Assert.That(function.Params, Is.EqualTo(new[] { "a", "b" }));
        Assert.That(function.Body.Count, Is.EqualTo(1));
        Assert.That(function.Body[0], Is.InstanceOf<ReturnStatement>());
    }

    [Test]
    public void Function_ValuedReturn_ParsesExpression()
    {
        var function = Parse("function add(a, b)\nreturn a + b\nendfunction").Functions["add"];

        var ret = (ReturnStatement)function.Body[0];
        Assert.That(ret.Value, Is.InstanceOf<BinaryExpression>());
        Assert.That(((BinaryExpression)ret.Value).Op, Is.EqualTo(BinaryOp.Add));
    }

    // --- Labels, jumps and returns ---------------------------------------------------------

    [Test]
    public void End_WithName_Parses()
    {
        var end = (EndStatement)Parse("end good").Statements[0];

        Assert.That(end.Ending, Is.EqualTo("good"));
    }

    [Test]
    public void Label_Parses()
    {
        var label = (LabelStatement)Parse("label start").Statements[0];

        Assert.That(label.Name, Is.EqualTo("start"));
        Assert.That(label.Source.File, Is.EqualTo("test.nfscript"));
        Assert.That(label.Source.Line, Is.EqualTo(1));
    }

    [Test]
    public void Jump_Plain_Parses()
    {
        var jump = (JumpStatement)Parse("jump intro").Statements[0];

        Assert.That(jump.Label, Is.EqualTo("intro"));
        Assert.That(jump.IsGosub, Is.False);
        Assert.That(jump.Args, Is.Empty);
    }

    [Test]
    public void Gosub_Plain_Parses()
    {
        var jump = (JumpStatement)Parse("gosub intro").Statements[0];

        Assert.That(jump.Label, Is.EqualTo("intro"));
        Assert.That(jump.IsGosub, Is.True);
        Assert.That(jump.Args, Is.Empty);
    }

    [Test]
    public void Gosub_WithExpressionArgs_Parses()
    {
        var jump = (JumpStatement)Parse("gosub intro(count, \"a\")").Statements[0];

        Assert.That(jump.IsGosub, Is.True);
        Assert.That(jump.Args.Count, Is.EqualTo(2));
        Assert.That(jump.Args[0], Is.InstanceOf<VariableExpression>());
        Assert.That(jump.Args[1], Is.InstanceOf<LiteralExpression>());
    }

    [Test]
    public void PlainReturn_InGosubTargetLabel_IsAllowed()
    {
        var script = Parse("gosub intro\nend\nlabel intro\nreturn");

        Assert.That(script.Statements.Count, Is.EqualTo(4));
        Assert.That(script.Statements[2], Is.InstanceOf<LabelStatement>());
        var ret = (ReturnStatement)script.Statements[3];
        Assert.That(ret.Value, Is.Null);
    }

    [Test]
    public void ValuedReturn_InGosubTargetLabel_Throws()
    {
        var ex = Assert.Throws<ParseException>(() => Parse("gosub intro\nend\nlabel intro\nreturn 1"));

        Assert.That(ex.Message, Does.Contain("return"));
        Assert.That(ex.Source.Line, Is.EqualTo(4));
    }

    [Test]
    public void PlainReturn_AtTopLevel_Throws()
    {
        var ex = Assert.Throws<ParseException>(() => Parse("return"));

        Assert.That(ex.Message, Does.Contain("return"));
    }

    // --- Assignments -----------------------------------------------------------------------

    [TestCase("+=", AssignOp.Add)]
    [TestCase("-=", AssignOp.Subtract)]
    [TestCase("*=", AssignOp.Multiply)]
    [TestCase("/=", AssignOp.Divide)]
    [TestCase("%=", AssignOp.Modulo)]
    public void CompoundAssignment_MapsToAssignOp(string op, AssignOp expected)
    {
        var set = (SetStatement)Parse($"set x {op} 1").Statements[0];

        Assert.That(set.Op, Is.EqualTo(expected));
        Assert.That(set.Target.Name, Is.EqualTo("x"));
    }

    [Test]
    public void Set_IndexTarget_ParsesPath()
    {
        var set = (SetStatement)Parse("set m[\"k\"] = 1").Statements[0];

        Assert.That(set.Target.Name, Is.EqualTo("m"));
        Assert.That(set.Target.Path, Is.EqualTo(new object[] { "k" }));
    }

    [Test]
    public void Set_MemberTarget_ParsesPath()
    {
        var set = (SetStatement)Parse("set m.key = 1").Statements[0];

        Assert.That(set.Target.Name, Is.EqualTo("m"));
        Assert.That(set.Target.Path, Is.EqualTo(new object[] { "key" }));
    }

    [Test]
    public void Set_MixedMemberAndIndexPath_Parses()
    {
        var set = (SetStatement)Parse("set m.a[\"k\"].b = 1").Statements[0];

        Assert.That(set.Target.Path, Is.EqualTo(new object[] { "a", "k", "b" }));
    }

    // --- Scopes and includes ---------------------------------------------------------------

    [Test]
    public void Local_ParsesNames()
    {
        var local = (LocalStatement)Parse("local a, b").Statements[0];

        Assert.That(local.Names, Is.EqualTo(new[] { "a", "b" }));
    }

    [Test]
    public void Params_ParsesNames()
    {
        var parameters = (ParamsStatement)Parse("params a, b").Statements[0];

        Assert.That(parameters.Names, Is.EqualTo(new[] { "a", "b" }));
    }

    [Test]
    public void Include_AddsToStatementsAndIncludes()
    {
        var script = Parse("include \"file.nfscript\"");

        var include = (IncludeStatement)script.Statements[0];
        Assert.That(include.Path, Is.EqualTo("file.nfscript"));
        Assert.That(script.Includes.Count, Is.EqualTo(1));
        Assert.That(script.Includes[0], Is.SameAs(include));
    }

    // --- Prose and commands ----------------------------------------------------------------

    [Test]
    public void Narration_HasNullCharacter()
    {
        var say = (SayStatement)Parse("> The night was dark.").Statements[0];

        Assert.That(say.CharacterId, Is.Null);
        Assert.That(say.Text.Parts.Count, Is.EqualTo(1));
        Assert.That(say.Text.Parts[0], Is.EqualTo("The night was dark."));
    }

    [Test]
    public void GenericCommand_KeepsRawArguments()
    {
        var command = (CommandStatement)Parse("wait 1").Statements[0];

        Assert.That(command.Name, Is.EqualTo("wait"));
        Assert.That(command.RawArgs, Is.EqualTo("1"));
    }

    [Test]
    public void BareCall_BecomesExprStatement()
    {
        var statement = (ExprStatement)Parse("f(x)").Statements[0];

        var call = (CallExpression)statement.Expr;
        Assert.That(call.Name, Is.EqualTo("f"));
        Assert.That(call.Args.Count, Is.EqualTo(1));
        Assert.That(call.Args[0], Is.InstanceOf<VariableExpression>());
    }

    // --- Choices ---------------------------------------------------------------------------

    [Test]
    public void Choice_OptionWithIdAndInterpolatedText_Parses()
    {
        var choice = (ChoiceStatement)Parse(
            "choice\n\"Hello {name}\" @opt1 -> label1\n\"Bye\" -> label2").Statements[0];

        Assert.That(choice.Options.Count, Is.EqualTo(2));

        var first = choice.Options[0];
        Assert.That(first.LineId, Is.EqualTo("opt1"));
        Assert.That(first.TargetLabel, Is.EqualTo("label1"));
        Assert.That(first.Text.Parts.Count, Is.EqualTo(2));
        Assert.That(first.Text.Parts[0], Is.EqualTo("Hello "));
        Assert.That(first.Text.Parts[1], Is.InstanceOf<VariableExpression>());
        Assert.That(((VariableExpression)first.Text.Parts[1]).Name, Is.EqualTo("name"));

        var second = choice.Options[1];
        Assert.That(second.LineId, Is.Null);
        Assert.That(second.Text.Parts[0], Is.EqualTo("Bye"));
    }

    // --- Dialogue tags ---------------------------------------------------------------------

    [Test]
    public void Dialogue_TrailingEmotionAndPosition_AreTags()
    {
        var say = (SayStatement)Parse("alice: Hi #happy left").Statements[0];

        Assert.That(say.Emotion, Is.EqualTo("happy"));
        Assert.That(say.Placement.X, Is.EqualTo(0.22f).Within(0.0001f));
        Assert.That(say.Text.Parts.Count, Is.EqualTo(1));
        Assert.That(say.Text.Parts[0], Is.EqualTo("Hi"));
    }

    [Test]
    public void Dialogue_EscapedTags_StayLiteralText()
    {
        var say = (SayStatement)Parse("alice: Hi \\#happy \\left").Statements[0];

        Assert.That(say.Emotion, Is.Null);
        Assert.That(say.Placement, Is.Null);
        Assert.That(say.Text.Parts.Count, Is.EqualTo(1));
        Assert.That(say.Text.Parts[0], Is.EqualTo("Hi #happy left"));
    }

    [Test]
    public void Dialogue_TrailingTransformTags_BecomePlacement()
    {
        var say = (SayStatement)Parse("alice: Hi #happy at 0.35 y 0.1 scale 1.2 z 5").Statements[0];

        Assert.That(say.Text.SourceText, Is.EqualTo("Hi"));
        Assert.That(say.Emotion, Is.EqualTo("happy"));
        Assert.That(say.Placement.X, Is.EqualTo(0.35f).Within(0.0001f));
        Assert.That(say.Placement.Y, Is.EqualTo(0.1f).Within(0.0001f));
        Assert.That(say.Placement.Scale, Is.EqualTo(1.2f).Within(0.0001f));
        Assert.That(say.Placement.Z, Is.EqualTo(5));
    }

    [Test]
    public void Dialogue_NegativeTransformNumber_IsATag()
    {
        var say = (SayStatement)Parse("alice: Hi at -5").Statements[0];

        Assert.That(say.Text.SourceText, Is.EqualTo("Hi"));
        Assert.That(say.Placement.X, Is.EqualTo(-5f).Within(0.0001f));
    }

    [Test]
    public void Dialogue_NegativeYTransformNumber_IsATag()
    {
        var say = (SayStatement)Parse("alice: Hi at 0.3 y -0.2").Statements[0];

        Assert.That(say.Text.SourceText, Is.EqualTo("Hi"));
        Assert.That(say.Placement.X, Is.EqualTo(0.3f).Within(0.0001f));
        Assert.That(say.Placement.Y, Is.EqualTo(-0.2f).Within(0.0001f));
    }

    [Test]
    public void Dialogue_PresetBeforePairs_Combines()
    {
        var say = (SayStatement)Parse("alice: Hi left scale 1.2").Statements[0];

        Assert.That(say.Placement.X, Is.EqualTo(0.22f).Within(0.0001f));
        Assert.That(say.Placement.Scale, Is.EqualTo(1.2f).Within(0.0001f));
    }

    [Test]
    public void Dialogue_NoTags_HasNoPlacement()
    {
        Assert.IsNull(((SayStatement)Parse("alice: Hi").Statements[0]).Placement);
    }

    [Test]
    public void Dialogue_TrailingNumberWithoutAKeyword_StaysText()
    {
        var say = (SayStatement)Parse("alice: score 5").Statements[0];

        Assert.That(say.Text.SourceText, Is.EqualTo("score 5"));
        Assert.IsNull(say.Placement);
    }

    [Test]
    public void Dialogue_EscapedTagWord_StaysText()
    {
        var say = (SayStatement)Parse(@"alice: stand \at 5").Statements[0];

        Assert.That(say.Text.SourceText, Is.EqualTo("stand at 5"));
        Assert.IsNull(say.Placement);
    }

    [Test]
    public void Narration_KeepsTransformWordsAsText()
    {
        var say = (SayStatement)Parse("> at 5 scale 2").Statements[0];

        Assert.That(say.Text.SourceText, Is.EqualTo("at 5 scale 2"));
        Assert.IsNull(say.Placement);
    }

    // --- Error paths -----------------------------------------------------------------------

    [Test]
    public void UnclosedIf_Throws()
    {
        var ex = Assert.Throws<ParseException>(() => Parse("if a > 1\nset x = 1"));

        Assert.That(ex.Message, Does.Contain("Unclosed"));
        Assert.That(ex.Message, Does.Contain("endif"));
        Assert.That(ex.Source.Line, Is.EqualTo(1));
    }

    [Test]
    public void StrayElseif_Throws()
    {
        var ex = Assert.Throws<ParseException>(() => Parse("elseif a\nset x = 1"));

        Assert.That(ex.Message, Does.Contain("elseif"));
    }

    [Test]
    public void MalformedSetTarget_Throws()
    {
        var ex = Assert.Throws<ParseException>(() => Parse("set 1 = 2"));

        Assert.That(ex.Message, Does.Contain("set"));
    }
}
