using NUnit.Framework;
using NovelForge.Runtime;

public class FunctionEvaluatorTests
{
    private static FunctionDefinition Def(string body) =>
        new DslParser().Parse("function f(a, b)\n" + body + "\nendfunction", "t").Functions["f"];

    private static object Call(FunctionDefinition fn, params object[] args) =>
        ScriptFunctionEvaluator.Evaluate(fn, args, new EvalContext(new VariableStore(), new ScriptScopeStack()));

    [Test]
    public void Return_ReturnsValue() => Assert.That(Call(Def("return a + b"), 2d, 3d), Is.EqualTo(5d));

    [Test]
    public void Local_DoesNotTouchGlobal()
    {
        var fn = Def("local t\nset t = 1\nset g = 99\nreturn t");
        Assert.That(Call(fn), Is.EqualTo(1d));
    }

    [Test]
    public void Set_NonLocal_WritesGlobal()
    {
        var globals = new VariableStore();
        var fn = Def("set g = 7\nreturn 0");
        ScriptFunctionEvaluator.Evaluate(fn, new object[0], new EvalContext(globals, new ScriptScopeStack()));
        Assert.That(globals.GetNumber("g"), Is.EqualTo(7d));
    }

    [Test]
    public void While_Loop_InFunction()
    {
        var fn = Def("set i = 0\nwhile i < 3\nset i = i + 1\nendwhile\nreturn i");
        Assert.That(Call(fn), Is.EqualTo(3d));
    }

    // The brief's snippet calls 'fib', but the helper defines the function as 'f'; the expected
    // value 6 (3+2+1+0) is the plain recursive sum, so the recursive call is 'f(a - 1)'.
    [Test]
    public void Recursion_Works() =>
        Assert.That(Call(Def("if a <= 0\nreturn 0\nelse\nreturn a + f(a - 1)\nendif"), 3d), Is.EqualTo(6d));

    [Test]
    public void Recursion_DepthLimit_Throws()
    {
        var fn = Def("return f(a + 1)");
        Assert.Throws<EvaluationException>(() => Call(fn, 0d));
    }

    [Test]
    public void Dialogue_InFunction_IsRejected()
    {
        var ex = Assert.Throws<ParseException>(() =>
            new DslParser().Parse("function f()\nalice: hi\nendfunction", "t"));
        Assert.That(ex.Message, Does.Contain("function"));
    }
}
