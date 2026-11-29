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

    [Test]
    public void DeepCopy_List_DetachesTheCopy()
    {
        var original = new System.Collections.Generic.List<object> { 1d, "a" };

        var copy = (System.Collections.Generic.List<object>)ValueOps.DeepCopy(original);
        original[0] = 99d;

        Assert.That(copy[0], Is.EqualTo(1d));
    }

    [Test]
    public void DeepCopy_Map_DetachesNestedContainers()
    {
        var original = new System.Collections.Generic.Dictionary<string, object>
        {
            ["items"] = new System.Collections.Generic.List<object> { 1d },
        };

        var copy = (System.Collections.Generic.Dictionary<string, object>)ValueOps.DeepCopy(original);
        ((System.Collections.Generic.List<object>)original["items"])[0] = 99d;

        Assert.That(((System.Collections.Generic.List<object>)copy["items"])[0], Is.EqualTo(1d));
    }

    [Test]
    public void DeepCopy_Scalars_ComeThroughAsIs()
    {
        Assert.That(ValueOps.DeepCopy((object)null), Is.Null);
        Assert.That(ValueOps.DeepCopy(2.5d), Is.EqualTo(2.5d));
        Assert.That(ValueOps.DeepCopy((object)true), Is.EqualTo(true));
        Assert.That(ValueOps.DeepCopy("text"), Is.EqualTo("text"));
    }

    [Test]
    public void DeepCopy_Dictionary_CopiesEveryValue()
    {
        var original = new System.Collections.Generic.Dictionary<string, object> { ["a"] = 1d, ["b"] = new System.Collections.Generic.List<object>() };

        var copy = ValueOps.DeepCopy(original);
        original["a"] = 2d;
        ((System.Collections.Generic.List<object>)original["b"]).Add(1d);

        Assert.That(copy["a"], Is.EqualTo(1d));
        Assert.That((System.Collections.Generic.List<object>)copy["b"], Is.Empty);
    }

    [Test]
    public void DeepCopy_SharedContainer_StaysShared()
    {
        var shared = new System.Collections.Generic.List<object> { 1d };
        var original = new System.Collections.Generic.Dictionary<string, object> { ["a"] = shared, ["b"] = shared };

        var copy = ValueOps.DeepCopy(original);

        Assert.That(copy["a"], Is.SameAs(copy["b"]));
        Assert.That(copy["a"], Is.Not.SameAs(shared));
    }

    [Test]
    public void DeepCopy_CyclicList_CopiesAsACycle()
    {
        var original = new System.Collections.Generic.List<object>();
        original.Add(original);

        var copy = (System.Collections.Generic.List<object>)ValueOps.DeepCopy(original);

        Assert.That(copy, Is.Not.SameAs(original));
        Assert.That(copy[0], Is.SameAs(copy));
    }
}
