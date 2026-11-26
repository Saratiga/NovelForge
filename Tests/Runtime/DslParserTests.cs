using NUnit.Framework;
using NovelForge.Runtime;
using System.Linq;

public class DslParserTests
{
    private static ParsedScript Parse(string s) => new DslParser().Parse(s, "test.nfscript");

    [Test]
    public void IfElseifElse_Parses()
    {
        var stmts = Parse("if a > 1\nset x = 1\nelseif a < 0\nset x = 2\nelse\nset x = 3\nendif").Statements;
        var ifStmt = (IfStatement)stmts[0];
        Assert.That(ifStmt.ElseIfs.Count, Is.EqualTo(1));
        Assert.That(ifStmt.ElseBody.Count, Is.EqualTo(1));
    }

    [Test]
    public void While_Parses() =>
        Assert.That(Parse("while x < 10\nset x = x + 1\nendwhile").Statements[0], Is.InstanceOf<WhileStatement>());

    [Test]
    public void Dialogue_Interpolation_BecomesTemplate()
    {
        var say = (SayStatement)Parse("alice: Hi {name}!").Statements[0];
        Assert.That(say.Text.Parts.Count, Is.EqualTo(3)); // "Hi ", VariableExpression, "!"
    }

    [Test]
    public void Choice_Condition_Parses()
    {
        var choice = (ChoiceStatement)Parse("choice\n\"go\" if flag -> label").Statements[0];
        Assert.That(choice.Options[0].Condition, Is.Not.Null);
        Assert.That(choice.Options[0].TargetLabel, Is.EqualTo("label"));
    }

    [Test]
    public void Return_OutsideFunctionOrGosub_Throws()
    {
        var ex = Assert.Throws<ParseException>(() => Parse("return"));
        Assert.That(ex.Message, Does.Contain("return"));
    }

    [Test]
    public void Gosub_WithArgs_Parses()
    {
        var jump = (JumpStatement)Parse("gosub intro(\"a\", 1)").Statements[0];
        Assert.That(jump.IsGosub, Is.True);
        Assert.That(jump.Args.Count, Is.EqualTo(2));
    }
}
