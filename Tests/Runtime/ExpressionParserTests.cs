using NUnit.Framework;
using NovelForge.Runtime;
using System.Collections.Generic;
using System.Linq;

public class ExpressionParserTests
{
    private static IExpression Parse(string src) => new ExpressionParser().Parse(new DslLexer(src).Tokenize());

    [Test]
    public void Precedence_MultiplyBeforeAdd()
    {
        var expr = (BinaryExpression)Parse("1 + 2 * 3");
        Assert.That(expr.Op, Is.EqualTo(BinaryOp.Add));
        Assert.That(((BinaryExpression)expr.Right).Op, Is.EqualTo(BinaryOp.Multiply));
    }

    [Test]
    public void And_BindsLowerThanComparison()
    {
        var expr = (BinaryExpression)Parse("a > 1 and b < 2");
        Assert.That(expr.Op, Is.EqualTo(BinaryOp.And));
    }

    [Test]
    public void Unary_Not_OfComparison()
    {
        var expr = (UnaryExpression)Parse("not a == 1");
        Assert.That(expr.Op, Is.EqualTo(UnaryOp.Not));
        Assert.That(expr.Operand, Is.InstanceOf<BinaryExpression>());
    }

    [Test]
    public void IndexAndMember()
    {
        var expr = (IndexExpression)Parse("list[0]");
        Assert.That(expr.Target, Is.InstanceOf<VariableExpression>());
    }

    [Test]
    public void Call_WithArgs()
    {
        var expr = (CallExpression)Parse("score(1, x)");
        Assert.That(expr.Name, Is.EqualTo("score"));
        Assert.That(expr.Args.Count, Is.EqualTo(2));
    }

    [Test]
    public void MapLiteral_Parses()
    {
        var expr = (MapLiteralExpression)Parse("{a: 1, \"b\": 2}");
        Assert.That(expr.Entries.Count, Is.EqualTo(2));
    }
}
