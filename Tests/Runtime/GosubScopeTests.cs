using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class GosubScopeTests
    {
        private static NovelScript Compile(string source) => new ScriptCompiler().Compile(source);

        private static PlaybackController Play(NovelScript script, StoryContext context)
        {
            var controller = new PlaybackController(script, context);
            CoroutineTestUtil.RunToCompletion(controller.RunAll());
            return controller;
        }

        [Test]
        public void Gosub_BindsParams_AndReturns()
        {
            var script = Compile(
                "set g = 1\n" +
                "gosub greet(\"Bob\")\n" +
                "set after = \"yes\"\n" +
                "jump done\n" +
                "label greet\n" +
                "params name\n" +
                "set greeting = \"Hi \" + name\n" +
                "set g = 2\n" +
                "return\n" +
                "label done\n");
            var context = new StoryContext();

            Play(script, context);

            Assert.That(context.Variables.TryGet("greeting", out object greeting), Is.True);
            Assert.That(greeting, Is.EqualTo("Hi Bob"));
            Assert.That(context.Variables.TryGet("after", out object after), Is.True);
            Assert.That(after, Is.EqualTo("yes"));
            Assert.That(context.Variables.TryGet("g", out object g), Is.True);
            Assert.That(g, Is.EqualTo(2.0));
        }

        [Test]
        public void Gosub_TooManyArguments_ReportsRuntimeErrorAndEndsPlayback()
        {
            var script = Compile(
                "gosub greet(\"x\", \"y\")\n" +
                "label greet\n" +
                "params a\n" +
                "return\n");

            LogAssert.Expect(LogType.Error,
                "NovelForge: runtime error at line 1: gosub argument count mismatch: " +
                "2 supplied, 1 declared by the target label.");

            var controller = Play(script, new StoryContext());

            Assert.That(controller.CurrentIndex, Is.GreaterThanOrEqualTo(script.Commands.Count));
        }

        [Test]
        public void Local_ShadowsGlobal_InsideGosub()
        {
            var script = Compile(
                "set g = 1\n" +
                "gosub greet(\"Bob\")\n" +
                "jump done\n" +
                "label greet\n" +
                "params name\n" +
                "local g\n" +
                "set g = 5\n" +
                "set seen = g\n" +
                "return\n" +
                "label done\n");
            var context = new StoryContext();

            Play(script, context);

            // The local write was visible inside the gosub...
            Assert.That(context.Variables.TryGet("seen", out object seen), Is.True);
            Assert.That(seen, Is.EqualTo(5.0));
            // ...but it never touched the global of the same name.
            Assert.That(context.Variables.TryGet("g", out object g), Is.True);
            Assert.That(g, Is.EqualTo(1.0));
        }

        [Test]
        public void Gosub_ReturnsWithTheScopeFramePopped()
        {
            var script = Compile(
                "set g = 1\n" +
                "gosub greet(\"Bob\")\n" +
                "jump done\n" +
                "label greet\n" +
                "params name\n" +
                "set g = 2\n" +
                "return\n" +
                "label done\n");
            var context = new StoryContext();

            Play(script, context);

            Assert.That(context.Scopes.Frames, Is.Empty);
            Assert.That(context.Variables.TryGet("g", out object g), Is.True);
            Assert.That(g, Is.EqualTo(2.0));
        }

        [Test]
        public void Return_InsideForInsideGosub_DropsEveryFrameOfTheCall()
        {
            var script = Compile(
                "set total = 0\n" +
                "gosub helper(\"p\")\n" +
                "jump done\n" +
                "label helper\n" +
                "params name\n" +
                "for x in [1, 2, 3]\n" +
                "set total = total + x\n" +
                "return\n" +
                "endfor\n" +
                "label done\n");
            var context = new StoryContext();

            Play(script, context);

            // 'return' leaves the loop before its PopScopeCommand, so the frame of the whole call
            // must be restored to the caller's depth rather than dropping a single frame.
            Assert.That(context.Scopes.Frames, Is.Empty);
            Assert.That(context.Variables.TryGet("total", out object total), Is.True);
            Assert.That(total, Is.EqualTo(1.0));
        }

        [Test]
        public void Gosub_WithoutParams_PushesNoFrame()
        {
            var context = new StoryContext();
            var pointer = new StoryPointer { Current = 3 };
            var command = new GosubCommand(10);

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.That(pointer.Current, Is.EqualTo(10));
            Assert.That(context.Scopes.Frames, Is.Empty);
            Assert.That(pointer.TryPop(out int returnIndex), Is.True);
            Assert.That(returnIndex, Is.EqualTo(4));
        }

        [Test]
        public void RestoreFrames_ReplacesTheStackWithCopies()
        {
            var scopes = new ScriptScopeStack();
            scopes.Push();
            scopes.Declare("a");
            scopes.Set("a", 1.0);

            var saved = new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { ["a"] = 1.0 },
                new Dictionary<string, object> { ["b"] = 2.0 },
            };

            scopes.RestoreFrames(saved);

            Assert.That(scopes.Frames, Has.Count.EqualTo(2));
            Assert.That(scopes.TryGet("a", out object a), Is.True);
            Assert.That(a, Is.EqualTo(1.0));

            // The restored stack owns copies: mutating the saved data cannot change live scopes.
            saved[0]["a"] = 99.0;
            Assert.That(scopes.TryGet("a", out a), Is.True);
            Assert.That(a, Is.EqualTo(1.0));
        }
    }
}
