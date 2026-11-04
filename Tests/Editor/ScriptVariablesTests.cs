using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class ScriptVariablesTests
    {
        [Test]
        public void Find_ReturnsNamesAndTypesInFirstSeenOrder()
        {
            var found = ScriptVariables.Find("set b = true\nset n = 3\nif f > 1.5\nendif\nset s = \"a\"\n");

            CollectionAssert.AreEqual(new[] { "b", "n", "f", "s" }, found.Select(v => v.Name));
            CollectionAssert.AreEqual(new[] { typeof(bool), typeof(int), typeof(float), typeof(string) }, found.Select(v => v.Type));
        }

        [Test]
        public void Find_NameInSetAndIf_IsListedOnce()
        {
            var found = ScriptVariables.Find("set n = 1\nif n == 1\nendif\nset n += 2\n");

            Assert.AreEqual(1, found.Count);
        }

        [Test]
        public void Find_ConflictingLiteralTypes_FirstWins()
        {
            var found = ScriptVariables.Find("set n = 1\nset n = \"text\"\n");

            Assert.AreEqual(typeof(int), found[0].Type);
        }

        [Test]
        public void Find_HandlesCrlfAndIndentedLines()
        {
            var found = ScriptVariables.Find("label a\r\n  set n = 1\r\n");

            Assert.AreEqual("n", found.Single().Name);
        }

        [TestCase("true", true)]
        [TestCase("false", false)]
        [TestCase("3", 3)]
        [TestCase("1.5", 1.5f)]
        [TestCase("\"a b\"", "a b")]
        public void TryParseLiteral_ParsesEachKind(string token, object expected)
        {
            Assert.IsTrue(ScriptCompiler.TryParseLiteral(token, out object value));
            Assert.AreEqual(expected, value);
        }

        [Test]
        public void TryParseLiteral_RejectsAnythingElse()
        {
            Assert.IsFalse(ScriptCompiler.TryParseLiteral("abc", out _));
        }

        [Test]
        public void Cached_ScansOncePerText()
        {
            var cached = new ScriptVariables.Cached();

            var first = cached.Find("set n = 1\n");

            Assert.That(cached.Find("set n = 1\n"), Is.SameAs(first));
            Assert.That(cached.Find("set m = 1\n"), Is.Not.SameAs(first));
            Assert.That(cached.Find("set m = 1\n")[0].Name, Is.EqualTo("m"));
        }
    }
}
