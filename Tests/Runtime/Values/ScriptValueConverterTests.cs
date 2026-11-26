using NUnit.Framework;
using Newtonsoft.Json;
using NovelForge.Runtime;
using System.Collections.Generic;

public class ScriptValueConverterTests
{
    [Test]
    public void RoundTrip_List_BecomesListNotJArray()
    {
        var store = new Dictionary<string, object> { ["x"] = new List<object> { 1d, 2d } };
        var settings = new JsonSerializerSettings { Converters = { new ScriptValueConverter() } };
        string json = JsonConvert.SerializeObject(store, settings);
        var back = JsonConvert.DeserializeObject<Dictionary<string, object>>(json, settings);
        Assert.That(back["x"], Is.InstanceOf<List<object>>());
        Assert.That(back["x"], Is.EquivalentTo(new List<object> { 1d, 2d }));
    }

    [Test]
    public void RoundTrip_Map_BecomesDictionaryNotJObject()
    {
        var store = new Dictionary<string, object> { ["x"] = new Dictionary<string, object> { ["k"] = 1d } };
        var settings = new JsonSerializerSettings { Converters = { new ScriptValueConverter() } };
        string json = JsonConvert.SerializeObject(store, settings);
        var back = JsonConvert.DeserializeObject<Dictionary<string, object>>(json, settings);
        Assert.That(back["x"], Is.InstanceOf<Dictionary<string, object>>());
    }
}
