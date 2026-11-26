using NUnit.Framework;
using NovelForge.Runtime;

public class ExpressionEvaluatorTests
{
    private static object Eval(string src, VariableStore vars = null)
    {
        var globals = vars ?? new VariableStore();
        return new ExpressionParser().Parse(new DslLexer(src).Tokenize())
            .Evaluate(new EvalContext(globals, new ScriptScopeStack()));
    }

    [Test]
    public void Arithmetic_Evaluates() => Assert.That(Eval("1 + 2 * 3"), Is.EqualTo(7d));

    [Test]
    public void And_ShortCircuits_DoesNotThrowOnRight() =>
        Assert.That(Eval("false and (1 / 0 > 0)"), Is.EqualTo(false));

    [Test]
    public void Variable_ReadsFromStore()
    {
        var v = new VariableStore(); v.Set("x", 5d);
        Assert.That(Eval("x * 2", v), Is.EqualTo(10d));
    }

    [Test]
    public void UndefinedVariable_IsNull() => Assert.That(Eval("nope"), Is.Null);

    [Test]
    public void Index_OnList()
    {
        var v = new VariableStore(); v.Set("list", new System.Collections.Generic.List<object> { 10d, 20d });
        Assert.That(Eval("list[1]", v), Is.EqualTo(20d));
    }

    [Test]
    public void Builtin_Random_InRange()
    {
        for (int i = 0; i < 100; i++)
        {
            double r = (double)Eval("random(1, 6)");
            Assert.That(r, Is.InRange(1, 6));
            Assert.That(r % 1, Is.EqualTo(0));
        }
    }

    [Test]
    public void Builtin_Len_OfString() => Assert.That(Eval("len(\"abc\")"), Is.EqualTo(3d));

    [Test]
    public void RuntimeError_SetsSource()
    {
        var ex = Assert.Throws<EvaluationException>(() => Eval("1 / 0"));
        Assert.That(ex.Message, Does.Contain("zero"));
    }
}
