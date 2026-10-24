using System.Linq;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ScriptCompilerLineTests
    {
        private const string Source =
            "label start\n" +   // 1
            "> One\n" +         // 2
            "\n" +              // 3
            "// note\n" +       // 4
            "set x = 1\n" +     // 5
            "choice\n" +        // 6
            "\"A\" -> a\n" +    // 7
            "// c\n" +          // 8
            "\"B\" -> b\n" +    // 9
            "label a\n" +       // 10
            "> A\n" +           // 11
            "label b\n" +       // 12
            "> B\n";            // 13

        private static int IndexOf<T>(NovelScript script, System.Func<T, bool> match = null) where T : Command =>
            script.Commands.Select((c, i) => (c, i)).First(p => p.c is T t && (match == null || match(t))).i;

        [Test]
        public void LineOf_FirstMiddleAndLast()
        {
            NovelScript script = new ScriptCompiler().Compile(Source);

            Assert.That(script.LineOf(0), Is.EqualTo(2));
            Assert.That(script.LineOf(IndexOf<SetVariableCommand>(script)), Is.EqualTo(5));
            Assert.That(script.LineOf(script.Commands.Count - 1), Is.EqualTo(13));
        }

        [Test]
        public void LineOf_ChoiceCommand()
        {
            NovelScript script = new ScriptCompiler().Compile(Source);

            Assert.That(script.LineOf(IndexOf<ChoiceCommand>(script)), Is.EqualTo(6));
            Assert.That(script.LineOf(IndexOf<ChoiceCommand>(script) + 1), Is.EqualTo(11), "first command after the options");
        }

        [Test]
        public void LineOf_OutOfRange()
        {
            NovelScript script = new ScriptCompiler().Compile(Source);

            Assert.That(script.LineOf(-1), Is.EqualTo(0));
            Assert.That(script.LineOf(script.Commands.Count), Is.EqualTo(0));
        }

        [Test]
        public void LineOf_CrlfSource()
        {
            NovelScript lf = new ScriptCompiler().Compile(Source);
            NovelScript crlf = new ScriptCompiler().Compile(Source.Replace("\n", "\r\n"));

            Assert.That(Enumerable.Range(0, crlf.Commands.Count).Select(crlf.LineOf),
                Is.EqualTo(Enumerable.Range(0, lf.Commands.Count).Select(lf.LineOf)));
        }

        [Test]
        public void LineOf_ElseAndEndifJumps()
        {
            NovelScript script = new ScriptCompiler().Compile(
                "label start\n" +    // 1
                "if x == 1\n" +      // 2
                "> yes\n" +          // 3
                "else\n" +           // 4
                "> no\n" +           // 5
                "endif\n" +          // 6
                "> after\n");        // 7

            int elseJump = IndexOf<JumpCommand>(script);
            Assert.That(script.LineOf(IndexOf<ConditionalJumpCommand>(script)), Is.EqualTo(2));
            Assert.That(script.LineOf(elseJump), Is.EqualTo(4));
            Assert.That(script.LineOf(script.Commands.Count - 1), Is.EqualTo(7));
        }

        [Test]
        public void ScriptBuiltWithoutLines_ReportsZero()
        {
            var script = new NovelScript(new Command[] { new ReturnCommand() }, new System.Collections.Generic.Dictionary<string, int>());

            Assert.That(script.LineOf(0), Is.EqualTo(0));
        }
    }
}
