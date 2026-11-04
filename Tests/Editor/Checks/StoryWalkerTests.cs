using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace NovelForge.Editor.Tests
{
    // Moved from «Синяя Цапля», where the walker was born; endings now come from 'end'.
    public class StoryWalkerTests
    {
        private static NovelScript Compile(string source) => new ScriptCompiler().Compile(source);

        private static ScriptIssue[] Of(WalkResult result, ScriptIssueKind kind) => result.Issues.Where(i => i.Kind == kind).ToArray();

        [Test]
        public void ScreenEffects_RunWithoutAPresenter()
        {
            var result = StoryWalker.Explore(Compile("label start\nfade out\nshake\nflash\nfade in\nend good\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "good" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void FindsBothEndingsOfABinaryChoice()
        {
            var result = StoryWalker.Explore(Compile(
@"label start
> Начало.
choice
""Налево"" -> a
""Направо"" -> b

label a
end a

label b
end b"));
            Assert.That(result.Endings, Is.EquivalentTo(new[] { "a", "b" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void ConditionalEndingNeedsState()
        {
            var result = StoryWalker.Explore(Compile(
@"label start
set x = 0
choice
""Взять"" -> take1
""Пропустить"" -> skip1

label take1
set x += 1
label skip1
choice
""Взять"" -> take2
""Пропустить"" -> skip2

label take2
set x += 1
label skip2
if x >= 2
    end secret
else
    end plain
endif"));
            Assert.That(result.Endings, Is.EquivalentTo(new[] { "secret", "plain" }));
        }

        [Test]
        public void ReportsDeadEnd()
        {
            var result = StoryWalker.Explore(Compile(
@"label start
choice
""Да"" -> yes
""Нет"" -> no

label yes
end yes

label no
> Тут история обрывается."));
            Assert.That(result.Endings, Is.EquivalentTo(new[] { "yes" }));
            Assert.That(Of(result, ScriptIssueKind.DeadEnd), Has.Length.EqualTo(1));
        }

        [Test]
        public void DeadEnd_HasTheLineWhereTheScriptStopped()
        {
            var result = StoryWalker.Explore(Compile(
@"label start
> Раз.
> Два."));
            ScriptIssue deadEnd = Of(result, ScriptIssueKind.DeadEnd).Single();
            Assert.That(deadEnd.Line, Is.EqualTo(3));
        }

        [Test]
        public void ReturnWithEmptyStack_IsADeadEnd_WithoutConsoleError()
        {
            var result = StoryWalker.Explore(Compile("label start\n> Раз.\nreturn\n"));

            Assert.That(Of(result, ScriptIssueKind.DeadEnd).Single().Line, Is.EqualTo(3));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ReportsLoopInsteadOfHanging()
        {
            var watch = Stopwatch.StartNew();
            var result = StoryWalker.Explore(Compile(
@"label a
> Снова.
jump a"));
            Assert.That(Of(result, ScriptIssueKind.Loop), Is.Not.Empty);
            Assert.That(Of(result, ScriptIssueKind.Loop)[0].Line, Is.GreaterThan(0));
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(10));
        }

        [Test]
        public void ChoiceHubThatChangesStateIsCappedAndReportedAsLoop()
        {
            var watch = Stopwatch.StartNew();
            var result = StoryWalker.Explore(Compile(
@"label hub
set n += 1
choice
""Ещё раз"" -> hub
""Уйти"" -> leave

label leave
end leave"), maxStates: 200);
            Assert.That(Of(result, ScriptIssueKind.Loop), Has.Length.EqualTo(1));
            Assert.That(result.Endings, Is.EquivalentTo(new[] { "leave" }));
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(10));
        }

        [Test]
        public void StatesWithSameTextButDifferentTypesAreNotMerged()
        {
            // Option 0 sets an int, option 1 a string with the same text; only the string fails "x == true".
            var result = StoryWalker.Explore(Compile(
@"label start
choice
""Число"" -> num
""Строка"" -> str

label num
set x = 1
jump meet

label str
set x = ""1""

label meet
choice
""Дальше"" -> check

label check
if x == true
    end ok
endif
end ok"));
            ScriptIssue deadEnd = Of(result, ScriptIssueKind.DeadEnd).Single();
            Assert.That(deadEnd.Message, Does.Contain("exception"));
            Assert.That(deadEnd.Line, Is.EqualTo(18));
        }

        [Test]
        public void CommandExceptionBecomesDeadEndWithoutStoppingTheWalk()
        {
            var result = StoryWalker.Explore(Compile(
@"label start
choice
""Сломать"" -> broken
""Нормально"" -> fine

label broken
set x = ""abc""
if x == true
    end never
endif
end never

label fine
end fine"));
            Assert.That(result.Endings, Is.EquivalentTo(new[] { "fine" }));
            Assert.That(Of(result, ScriptIssueKind.DeadEnd), Has.Length.EqualTo(1));
        }

        [Test]
        public void LoggingIsRestored()
        {
            StoryWalker.Explore(Compile("label start\nset x = \"abc\"\nif x == true\nend a\nendif\nend b\n"));
            StoryWalker.RandomRuns(Compile("label start\nreturn\n"), 2, 1);

            Assert.That(Debug.unityLogger.logEnabled, Is.True);
        }

        [Test]
        public void RandomRunsCountTimeouts()
        {
            var stats = StoryWalker.RandomRuns(Compile(
@"label a
> Снова.
jump a"), 3, 1, maxSteps: 1000);
            Assert.That(stats.TimedOutRuns, Is.EqualTo(3));
            Assert.That(stats.CompletedRuns, Is.EqualTo(0));
        }

        [Test]
        public void DeduplicatesConvergingBranches()
        {
            var source = new StringBuilder("label start\n");
            for (int i = 0; i < 10; i++)
                source.Append($"choice\n\"Первый\" -> c{i}\n\"Второй\" -> c{i}\n\nlabel c{i}\n");
            source.Append("end done\n");

            var result = StoryWalker.Explore(Compile(source.ToString()));
            Assert.That(result.Endings, Is.EquivalentTo(new[] { "done" }));
            Assert.That(result.StatesVisited, Is.LessThanOrEqualTo(20));
        }

        [Test]
        public void RandomRunsCountWords()
        {
            var stats = StoryWalker.RandomRuns(Compile(
@"label start
vera: Раз два три
> Четыре пять шесть
end done"), 5, 1);
            Assert.That(stats.MinWords, Is.EqualTo(6));
            Assert.That(stats.MaxWords, Is.EqualTo(6));
            Assert.That(stats.AverageWords, Is.EqualTo(6));
            Assert.That(stats.EndingCounts["done"], Is.EqualTo(5));
        }
    }
}
