using System.Collections.Generic;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class RestPointHookTests
    {
        [Test]
        public void SayLine_FiresTheHook_BeforeShowing_WithTheSceneAlreadySet()
        {
            var order = new List<string>();
            var dialogue = new RecordingDialoguePresenter();
            dialogue.OnShowLine = () => order.Add("show");
            var context = new StoryContext { Dialogue = dialogue, Actors = new RecordingActorPresenter() };
            context.OnRestPoint = () =>
            {
                order.Add("rest");
                Assert.That(context.Scene.Actors["alice"].Emotion, Is.EqualTo("happy"),
                    "the line's actor pose is part of the record");
            };
            var line = new SayLineCommand("alice", TextTemplate.Parse("Hi"), "happy", null, null);

            CoroutineTestUtil.RunToCompletion(line.Execute(context, null));

            Assert.That(order, Is.EqualTo(new[] { "rest", "show" }));
        }

        [Test]
        public void SayLine_WithoutADialoguePresenter_FiresNothing()
        {
            int fired = 0;
            var context = new StoryContext { OnRestPoint = () => fired++ };
            var line = new SayLineCommand("alice", TextTemplate.Parse("Hi"), null, null, null);

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error,
                new System.Text.RegularExpressions.Regex("no IDialoguePresenter wired"));
            CoroutineTestUtil.RunToCompletion(line.Execute(context, null));

            Assert.That(fired, Is.EqualTo(0));
        }

        [Test]
        public void Choice_FiresTheHook_AfterBeforeChoice_BeforePresenting()
        {
            var order = new List<string>();
            var choices = new RecordingChoicePresenter();
            choices.OnPresent = () => order.Add("present");
            var context = new StoryContext { Choices = choices };
            context.OnBeforeChoice = () => order.Add("beforeChoice");
            context.OnRestPoint = () => order.Add("rest");
            var choice = new ChoiceCommand(
                new[] { TextTemplate.Parse("a") }, new string[] { null }, null, 1);
            choice.ResolveTarget(0, 0);

            CoroutineTestUtil.RunToCompletion(choice.Execute(context, new StoryPointer()));

            Assert.That(order, Is.EqualTo(new[] { "beforeChoice", "rest", "present" }));
        }

        [Test]
        public void Choice_WithEveryOptionHidden_FiresNothing()
        {
            int fired = 0;
            var context = new StoryContext { OnRestPoint = () => fired++ };
            context.Variables.Set("flag", false);
            var choice = new ChoiceCommand(
                new[] { TextTemplate.Parse("a") }, new string[] { null },
                new IExpression[] { new LiteralExpression(false) }, 1);

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning,
                new System.Text.RegularExpressions.Regex("every choice option is hidden"));
            CoroutineTestUtil.RunToCompletion(choice.Execute(context, null));

            Assert.That(fired, Is.EqualTo(0));
        }
    }
}
