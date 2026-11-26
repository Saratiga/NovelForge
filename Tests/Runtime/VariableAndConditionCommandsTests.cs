using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class VariableAndConditionCommandsTests
    {
        private static IExpression Number(double value) => new LiteralExpression(value);
        private static IExpression Variable(string name) => new VariableExpression(name);

        private static IExpression Compare(BinaryOp op, string name, double value) =>
            new BinaryExpression(op, Variable(name), Number(value));

        private static IExpression Compare(BinaryOp op, string name, string value) =>
            new BinaryExpression(op, Variable(name), new LiteralExpression(value));

        [Test]
        public void SetVariable_Assign_SetsExactValue()
        {
            var context = new StoryContext();
            var pointer = new StoryPointer();
            var command = new SetVariableCommand(new LValue("playerName"), AssignOp.Assign, new LiteralExpression("Kai"));

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual("Kai", context.Variables.GetString("playerName"));
        }

        [Test]
        public void SetVariable_Add_IncrementsExistingValue()
        {
            var context = new StoryContext();
            context.Variables.Set("relationship", 2);
            var pointer = new StoryPointer();
            var command = new SetVariableCommand(new LValue("relationship"), AssignOp.Add, Number(1));

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(3, context.Variables.GetInt("relationship"));
        }

        [Test]
        public void SetVariable_Subtract_DecrementsExistingValue()
        {
            var context = new StoryContext();
            context.Variables.Set("relationship", 2);
            var pointer = new StoryPointer();
            var command = new SetVariableCommand(new LValue("relationship"), AssignOp.Subtract, Number(1));

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(1, context.Variables.GetInt("relationship"));
        }

        [Test]
        public void SetVariable_ElementTarget_WritesIntoTheList()
        {
            var context = new StoryContext();
            context.Variables.Set("items", new System.Collections.Generic.List<object> { 1d, 2d, 3d });
            var pointer = new StoryPointer();
            var command = new SetVariableCommand(
                new LValue("items", new object[] { 1 }), AssignOp.Assign, Number(9));

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            var items = (System.Collections.Generic.List<object>)context.Variables.Export()["items"];
            Assert.AreEqual(9d, items[1]);
        }

        [Test]
        public void ConditionalJump_NumericTrue_DoesNotJump()
        {
            var context = new StoryContext();
            context.Variables.Set("relationship", 5);
            var pointer = new StoryPointer { Current = 0 };
            var command = new ConditionalJumpCommand(Compare(BinaryOp.GreaterOrEqual, "relationship", 3), falseTargetIndex: 10);

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(0, pointer.Current);
        }

        [Test]
        public void ConditionalJump_NumericFalse_JumpsToFalseTarget()
        {
            var context = new StoryContext();
            context.Variables.Set("relationship", 1);
            var pointer = new StoryPointer { Current = 0 };
            var command = new ConditionalJumpCommand(Compare(BinaryOp.GreaterOrEqual, "relationship", 3), falseTargetIndex: 10);

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(10, pointer.Current);
        }

        [Test]
        public void ConditionalJump_StringEquality_Works()
        {
            var context = new StoryContext();
            context.Variables.Set("route", "good");
            var pointer = new StoryPointer { Current = 0 };
            var command = new ConditionalJumpCommand(Compare(BinaryOp.Equal, "route", "good"), falseTargetIndex: 10);

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(0, pointer.Current);
        }

        [Test]
        public void ConditionalJump_BoolEquality_Works()
        {
            var context = new StoryContext();
            context.Variables.Set("metAlice", true);
            var pointer = new StoryPointer { Current = 0 };
            var command = new ConditionalJumpCommand(
                new BinaryExpression(BinaryOp.Equal, Variable("metAlice"), new LiteralExpression(false)),
                falseTargetIndex: 10);

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(10, pointer.Current);
        }

        [Test]
        public void ConditionalJump_OrderingStrings_UsesOrdinalComparison()
        {
            var context = new StoryContext();
            context.Variables.Set("route", "zebra");
            var pointer = new StoryPointer { Current = 0 };
            var command = new ConditionalJumpCommand(Compare(BinaryOp.Greater, "route", "apple"), falseTargetIndex: 10);

            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(0, pointer.Current);
        }

        [Test]
        public void ConditionalJump_NonBoolCondition_LogsErrorAndEndsPlayback()
        {
            var context = new StoryContext();
            context.Variables.Set("route", "good");
            var pointer = new StoryPointer { Current = 0 };
            var command = new ConditionalJumpCommand(Variable("route"), falseTargetIndex: 10)
            {
                Source = new SourceRef { Line = 7 },
            };

            LogAssert.Expect(LogType.Error, "NovelForge: runtime error at line 7: Expected a bool.");
            CoroutineTestUtil.RunToCompletion(command.Execute(context, pointer));

            Assert.AreEqual(NovelScript.FinishedOffset, pointer.Current);
        }
    }
}
