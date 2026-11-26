using NUnit.Framework;
using NovelForge.Runtime;

public class ScriptValueTests
{
    [Test]
    public void Add_NumberPlusNumber_Adds() =>
        Assert.That(ValueOps.Add(2d, 3d), Is.EqualTo(5d));

    [Test]
    public void Add_StringPlusString_Concatenates() =>
        Assert.That(ValueOps.Add("ab", "cd"), Is.EqualTo("abcd"));

    [Test]
    public void Add_ListPlusList_Concatenates()
    {
        var list = ValueOps.Add(new System.Collections.Generic.List<object> { 1d }, new System.Collections.Generic.List<object> { 2d });
        Assert.That(list, Is.EquivalentTo(new System.Collections.Generic.List<object> { 1d, 2d }));
    }

    [Test]
    public void Add_NumberPlusString_Throws() =>
        Assert.Throws<EvaluationException>(() => ValueOps.Add(1d, "x"));

    [Test]
    public void Divide_ByZero_Throws() =>
        Assert.Throws<EvaluationException>(() => ValueOps.Divide(1d, 0d));

    [Test]
    public void Equal_NumberVsString_IsFalse() =>
        Assert.That(ValueOps.Equal(1d, "1"), Is.False);

    [Test]
    public void ValueToString_WholeDouble_HasNoDot() =>
        Assert.That(ValueOps.ValueToString(2d), Is.EqualTo("2"));

    [Test]
    public void ValueToString_Half_HasDot() =>
        Assert.That(ValueOps.ValueToString(2.5d), Is.EqualTo("2.5"));
}
