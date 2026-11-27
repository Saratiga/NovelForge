using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class DslAutocompleteProviderTests
    {
        [Test]
        public void GetCandidates_FiltersByPartialWordBeforeCursor_PrefixMatchesFirst()
        {
            var commands = new[] { "bg", "background_music", "wait" };

            var result = DslAutocompleteProvider.GetCandidates("b", 1, commands, System.Array.Empty<string>());

            CollectionAssert.AreEqual(new[] { "background_music", "bg", "break" }, result);
        }

        [Test]
        public void GetCandidates_IncludesContainsMatchesAfterPrefixMatches()
        {
            var commands = new[] { "unbg", "bg" };

            var result = DslAutocompleteProvider.GetCandidates("bg", 2, commands, System.Array.Empty<string>());

            CollectionAssert.AreEqual(new[] { "bg", "unbg" }, result);
        }

        [Test]
        public void GetCandidates_ExtractsLabelsFromSourceText_RegardlessOfOtherContent()
        {
            string source = "label greet\njump nowhere_undefined\nlabel farewell\n";

            var result = DslAutocompleteProvider.GetCandidates(source, source.Length, System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.AreEqual(new[] { "farewell", "greet" }, result);
        }

        [Test]
        public void GetCandidates_MergesCommandsCharactersAndLabels_DeduplicatingRepeats()
        {
            string source = "label Alice\n";
            var commands = new[] { "bg" };
            var characters = new[] { "Alice", "Bob" };

            var result = DslAutocompleteProvider.GetCandidates(source, 0, commands, characters);

            CollectionAssert.AreEqual(new[] { "Alice", "bg", "Bob" }, result);
        }

        [Test]
        public void GetCandidates_CursorMidWord_ExtractsPartialUpToCursorOnly()
        {
            var commands = new[] { "greet", "growl" };

            var result = DslAutocompleteProvider.GetCandidates("jump gr", 7, commands, System.Array.Empty<string>());

            CollectionAssert.AreEqual(new[] { "greet", "growl" }, result);
        }

        [Test]
        public void GetCandidates_NullOrEmptySource_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => DslAutocompleteProvider.GetCandidates(null, 0, System.Array.Empty<string>(), System.Array.Empty<string>()));
            Assert.DoesNotThrow(() => DslAutocompleteProvider.GetCandidates(string.Empty, 0, null, null));
        }

        [Test]
        public void GetCandidates_OffersLabelsTheCompilerAccepts_NotTabSeparatedOnes()
        {
            string source = "label spaced\nlabel\ttabbed\n";

            var labels = DslAutocompleteProvider.GetCandidates(source, source.Length, System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.Contains(labels, "spaced");
            CollectionAssert.DoesNotContain(labels, "tabbed");
        }

        [Test]
        public void GetCandidates_WithDefaultRegistryNames_OffersCustomCommand()
        {
            var result = DslAutocompleteProvider.GetCandidates("test_e", 6,
                NovelForge.Runtime.CommandRegistry.CreateDefault().RegisteredNames, System.Array.Empty<string>());

            CollectionAssert.Contains(result, "test_editor_cmd");
        }

        [Test]
        public void GetCandidates_AtLineStart_SuggestsTheNewKeywords()
        {
            var expectedByPrefix = new (string Prefix, string Keyword)[]
            {
                ("wh", "while"),
                ("elsei", "elseif"),
                ("cont", "continue"),
                ("endf", "endfor"),
                ("func", "function"),
                ("params", "params"),
                ("inclu", "include"),
            };

            foreach ((string prefix, string keyword) in expectedByPrefix)
            {
                var result = DslAutocompleteProvider.GetCandidates(prefix, prefix.Length,
                    System.Array.Empty<string>(), System.Array.Empty<string>());

                CollectionAssert.Contains(result, keyword);
            }
        }

        [Test]
        public void GetCandidates_InExpression_SuggestsFunctionsAndVariables()
        {
            string source = "function roll(dice)\n  set total = 0\n  return total\nendfunction\nset result = ";

            var result = DslAutocompleteProvider.GetCandidates(source, source.Length,
                System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.Contains(result, "roll");
            CollectionAssert.Contains(result, "total");
            CollectionAssert.Contains(result, "dice");
        }

        [Test]
        public void GetCandidates_InExpression_SuggestsLogicalKeywords()
        {
            var result = DslAutocompleteProvider.GetCandidates("if ", 3,
                System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.Contains(result, "and");
            CollectionAssert.Contains(result, "or");
            CollectionAssert.Contains(result, "not");
            CollectionAssert.Contains(result, "true");
            CollectionAssert.Contains(result, "false");
            CollectionAssert.Contains(result, "null");
        }

        [Test]
        public void GetCandidates_InInterpolation_SuggestsVariables()
        {
            string source = "set health = 10\nAlice: HP {hea";

            var result = DslAutocompleteProvider.GetCandidates(source, source.Length,
                System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.Contains(result, "health");
        }

        [Test]
        public void GetCandidates_InChoiceCondition_SuggestsVariables()
        {
            string source = "set score = 3\n\"Yes\" if sco";

            var result = DslAutocompleteProvider.GetCandidates(source, source.Length,
                System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.Contains(result, "score");
        }

        [Test]
        public void GetCandidates_InForLoopAndLocalLists_SuggestsVariableNames()
        {
            string source = "for item in items\nendfor\nlocal cached, temp\nset x = ";

            var result = DslAutocompleteProvider.GetCandidates(source, source.Length,
                System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.Contains(result, "item");
            CollectionAssert.Contains(result, "cached");
            CollectionAssert.Contains(result, "temp");
        }

        [Test]
        public void GetCandidates_OutsideExpression_DoesNotSuggestVariablesOrFunctions()
        {
            string source = "function roll(dice)\nendfunction\nset total = 1\njump ";

            var result = DslAutocompleteProvider.GetCandidates(source, source.Length,
                System.Array.Empty<string>(), System.Array.Empty<string>());

            CollectionAssert.DoesNotContain(result, "roll");
            CollectionAssert.DoesNotContain(result, "total");
        }
    }
}
