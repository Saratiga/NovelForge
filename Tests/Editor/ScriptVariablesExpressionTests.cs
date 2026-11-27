using System;
using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    // ScriptVariables now reads the statement AST, so it sees every name an expression mentions
    // and the new statement forms (for/while/elseif), not just the old "set x = literal" shape.
    public class ScriptVariablesExpressionTests
    {
        private static string[] Names(string source) => ScriptVariables.Find(source).Select(v => v.Name).ToArray();

        private static Type TypeOf(string source, string name) =>
            ScriptVariables.Find(source).Single(v => v.Name == name).Type;

        [Test]
        public void Find_SetExpression_CollectsTargetThenEveryNameInTheExpression()
        {
            CollectionAssert.AreEqual(new[] { "total", "price", "count" },
                Names("set total = price * count + 1\n"));
        }

        [Test]
        public void Find_IfCondition_CollectsEveryNameInTheExpression()
        {
            CollectionAssert.AreEqual(new[] { "score", "best", "flag" },
                Names("if score > best and flag\nendif\n"));
        }

        [Test]
        public void Find_ElseIfAndWhileConditions_AreWalked()
        {
            var found = ScriptVariables.Find(
                "if a\nelseif b\nwhile c\nendwhile\nendif\n");

            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, found.Select(v => v.Name));
        }

        [Test]
        public void Find_ForLoop_CollectsTheLoopVariableAndTheIterable()
        {
            CollectionAssert.AreEqual(new[] { "item", "items", "last" },
                Names("for item in items\nset last = item\nendfor\n"));
        }

        [Test]
        public void Find_NestedStatements_KeepSourceOrder()
        {
            CollectionAssert.AreEqual(
                new[] { "total", "n", "inside" },
                Names("set total = 0\nfor n in [1, 2]\nif n > 1\nset inside = total\nendif\nendfor\n"));
        }

        [Test]
        public void Find_LiteralTypes_KeepTheDebuggerFields()
        {
            var found = ScriptVariables.Find(
                "set n = 3\nset ratio = 1.5\nset on = true\nset name = \"Vera\"\n");

            CollectionAssert.AreEqual(
                new[] { typeof(int), typeof(float), typeof(bool), typeof(string) },
                found.Select(v => v.Type));
        }

        [Test]
        public void Find_ComparisonLiteral_GivesTheVariableAType()
        {
            Assert.That(TypeOf("if count > 3\nendif\n", "count"), Is.EqualTo(typeof(int)));
            Assert.That(TypeOf("if ratio < 2.5\nendif\n", "ratio"), Is.EqualTo(typeof(float)));
            Assert.That(TypeOf("if name == \"Vera\"\nendif\n", "name"), Is.EqualTo(typeof(string)));
            Assert.That(TypeOf("if on != true\nendif\n", "on"), Is.EqualTo(typeof(bool)));
        }

        [Test]
        public void Find_NamesFromTheStateStore_AreListedOnce()
        {
            var found = ScriptVariables.Find("set n = 1\nif n > 0\nset n += 2\nendif\n");

            Assert.That(found.Count, Is.EqualTo(1));
            Assert.That(found[0].Name, Is.EqualTo("n"));
        }

        [Test]
        public void Find_LocalAndParamsNames_AreNotReportedAsGlobals()
        {
            var found = ScriptVariables.Find(
                "function twice(n)\nlocal copy\nset copy = n\nreturn copy * 2\nendfunction\nset x = twice(2)\n");

            CollectionAssert.DoesNotContain(new[] { "n", "copy" }, found.Select(v => v.Name).ToArray());
            CollectionAssert.Contains(found.Select(v => v.Name).ToArray(), "x");
        }

        [Test]
        public void Find_IncludeAndChoice_DoNotThrow()
        {
            string source = "include \"chapter2.nfscript\"\nlabel start\nchoice\n\"Go\" if flag -> a\nlabel a\nend good\n";

            Assert.DoesNotThrow(() => ScriptVariables.Find(source));
            CollectionAssert.Contains(Names(source), "flag");
        }

        [Test]
        public void Find_SourceThatDoesNotParse_ReturnsNoVariablesInsteadOfThrowing()
        {
            Assert.DoesNotThrow(() => ScriptVariables.Find("label start\nset x =\n"));
            Assert.That(ScriptVariables.Find("label start\nset x =\n"), Is.Empty);
        }
    }
}
