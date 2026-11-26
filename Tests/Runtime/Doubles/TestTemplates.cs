using System;

namespace NovelForge.Runtime.Tests
{
    // Test-only helpers for building the input side of the runtime commands.
    public static class TestTemplates
    {
        public static TextTemplate Literal(string text) => new TextTemplate(new object[] { text });

        public static TextTemplate[] Literals(params string[] texts) => Array.ConvertAll(texts, Literal);
    }
}
