using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class ActorCommandTests
    {
        private static StoryContext ContextWith(IActorPresenter actors) =>
            new() { Actors = actors, Dialogue = new RecordingDialoguePresenter() };

        private sealed class SlowMovePresenter : IActorPresenter
        {
            public bool Finished;
            public IEnumerator ShowActor(ActorState state) { yield break; }
            public IEnumerator MoveActor(string characterId, ActorState target, float seconds)
            {
                yield return null;   // the tween takes a frame
                Finished = true;
            }
            public void BeginMove(string characterId, ActorState target, float seconds) { }
            public IEnumerator HideActor(string characterId) { yield break; }
            public IEnumerator HideAllActors() { yield break; }
            public void ResetView() { }
        }

        [Test]
        public void Show_ParsesAllFields()
        {
            var command = new ShowActorCommand("mc #happy at 0.35 scale 1.2 z 5");

            Assert.AreEqual("mc", command.CharacterId);
            Assert.AreEqual("happy", command.Emotion);
            Assert.AreEqual(0.35f, command.Placement.X.Value, 0.0001f);
            Assert.AreEqual(1.2f, command.Placement.Scale.Value, 0.0001f);
            Assert.AreEqual(5, command.Placement.Z.Value);
            Assert.IsNull(command.Placement.Y);
        }

        [Test]
        public void Show_ParsesPreset()
        {
            Assert.AreEqual(0.22f, new ShowActorCommand("mc #happy left").Placement.X.Value, 0.0001f);
        }

        [Test]
        public void Show_EmptyArgs_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ShowActorCommand(""));
        }

        [Test]
        public void Show_UpsertsTheSceneAndDelegates()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);

            CoroutineTestUtil.RunToCompletion(new ShowActorCommand("mc #happy at 0.35").Execute(context, new StoryPointer()));

            Assert.AreEqual(0.35f, context.Scene.Actors["mc"].X, 0.0001f);
            Assert.AreEqual("happy", context.Scene.Actors["mc"].Emotion);
            Assert.AreEqual(0.35f, actors.ShowCalls[0].X, 0.0001f);
        }

        [Test]
        public void Show_KeepsTheFieldsItDoesNotMention()
        {
            var context = ContextWith(new RecordingActorPresenter());
            CoroutineTestUtil.RunToCompletion(new ShowActorCommand("mc #happy at 0.3").Execute(context, new StoryPointer()));

            CoroutineTestUtil.RunToCompletion(new ShowActorCommand("mc scale 1.5").Execute(context, new StoryPointer()));

            Assert.AreEqual(0.3f, context.Scene.Actors["mc"].X, 0.0001f);
            Assert.AreEqual(1.5f, context.Scene.Actors["mc"].Scale, 0.0001f);
        }

        [Test]
        public void Move_ParsesPresetSecondsAndNowait()
        {
            var command = new MoveActorCommand("mc to right in 0.8 nowait");

            Assert.AreEqual("mc", command.CharacterId);
            Assert.AreEqual(0.78f, command.Placement.X.Value, 0.0001f);
            Assert.AreEqual(0.8f, command.Seconds, 0.0001f);
            Assert.IsTrue(command.NoWait);
        }

        [Test]
        public void Move_WithoutIn_Throws()
        {
            Assert.Throws<ArgumentException>(() => new MoveActorCommand("mc to right"));
        }

        [Test]
        public void Move_BlocksUntilTheTweenEnds()
        {
            var presenter = new SlowMovePresenter();
            var context = ContextWith(presenter);
            context.Scene.UpsertActor("mc", "happy", null);
            var move = new MoveActorCommand("mc to 0.6 in 0.5");

            IEnumerator run = move.Execute(context, new StoryPointer());
            CoroutineTestUtil.StepToTheFirstSuspension(run);
            Assert.IsFalse(presenter.Finished, "the script waits on the move");
            // The command yielded the move's tween; drive that nested routine to its end.
            CoroutineTestUtil.RunToCompletion((IEnumerator)run.Current);
            Assert.IsTrue(presenter.Finished);
        }

        [Test]
        public void Move_Nowait_ReturnsAtOnceButSavesTheTarget()
        {
            var presenter = new RecordingActorPresenter();
            var context = ContextWith(presenter);
            context.Scene.UpsertActor("mc", "happy", null);

            CoroutineTestUtil.RunToCompletion(new MoveActorCommand("mc to 0.6 in 5 nowait").Execute(context, new StoryPointer()));

            Assert.AreEqual(1, presenter.BeginMoveCalls.Count);
            Assert.IsEmpty(presenter.MoveCalls);
            Assert.AreEqual(0.6f, context.Scene.Actors["mc"].X, 0.0001f,
                "the target is the saved state at once — a save or rollback lands at the destination");
        }

        [Test]
        public void Move_ActorNotShown_LogsErrorAndDoesNotThrow()
        {
            LogAssert.Expect(LogType.Error, "NovelForge: actor 'mc' is not on screen — 'show' it before 'move'.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(
                new MoveActorCommand("mc to 0.5 in 1").Execute(ContextWith(new RecordingActorPresenter()), new StoryPointer())));
        }

        [Test]
        public void Hide_ByCharacterId_RemovesFromSceneAndDelegates()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);
            context.Scene.UpsertActor("mc", "happy", new ActorPlacement { X = 0.3f });

            CoroutineTestUtil.RunToCompletion(new HideActorCommand("mc").Execute(context, new StoryPointer()));

            Assert.IsEmpty(context.Scene.Actors);
            Assert.AreEqual(new[] { "mc" }, actors.HideCalls);
        }

        [Test]
        public void Hide_ByPreset_FindsWhoeverStandsThere()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);
            context.Scene.UpsertActor("mc", "happy", ActorPlacement.ForPosition("left"));

            CoroutineTestUtil.RunToCompletion(new HideActorCommand("left").Execute(context, new StoryPointer()));

            Assert.AreEqual(new[] { "mc" }, actors.HideCalls);
            Assert.IsEmpty(context.Scene.Actors);
        }

        [Test]
        public void Hide_NobodyThere_IsASilentNoOp()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);

            CoroutineTestUtil.RunToCompletion(new HideActorCommand("left").Execute(context, new StoryPointer()));

            Assert.IsEmpty(actors.HideCalls);
        }

        [Test]
        public void Hide_ByPreset_SkipsNullSceneEntries()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);
            context.Scene.Actors["ghost"] = null;

            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(
                new HideActorCommand("left").Execute(context, new StoryPointer())));

            Assert.IsEmpty(actors.HideCalls);
        }

        [Test]
        public void SayLine_WithTransformTags_UpsertsAndShows()
        {
            var actors = new RecordingActorPresenter();
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Actors = actors, Dialogue = dialogue };
            var line = new SayLineCommand("alice", TestTemplates.Literal("Hi"), "happy",
                new ActorPlacement { X = 0.35f, Scale = 1.2f }, "id1");

            CoroutineTestUtil.RunToCompletion(line.Execute(context, new StoryPointer()));

            Assert.AreEqual(0.35f, context.Scene.Actors["alice"].X, 0.0001f);
            Assert.AreEqual(1.2f, context.Scene.Actors["alice"].Scale, 0.0001f);
            Assert.AreEqual("happy", actors.ShowCalls[0].Emotion);
            Assert.AreEqual(("alice", "Hi", false), dialogue.Calls[0]);
        }

        [Test]
        public void SayLine_PlacementWithoutEmotion_MovesOnlyAnActorOnScreen()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);

            // Not on screen: the tags are ignored, like a lone position word before.
            CoroutineTestUtil.RunToCompletion(new SayLineCommand("alice", TestTemplates.Literal("Hi"), null,
                ActorPlacement.ForPosition("left"), null).Execute(context, new StoryPointer()));
            Assert.IsEmpty(context.Scene.Actors);
            Assert.IsEmpty(actors.ShowCalls);

            // On screen: the line moves it.
            context.Scene.UpsertActor("bob", "happy", null);
            CoroutineTestUtil.RunToCompletion(new SayLineCommand("bob", TestTemplates.Literal("Hi"), null,
                new ActorPlacement { X = 0.4f }, null).Execute(context, new StoryPointer()));
            Assert.AreEqual(0.4f, context.Scene.Actors["bob"].X, 0.0001f);
            Assert.AreEqual(1, actors.ShowCalls.Count);
        }

        [Test]
        public void Registry_CreatesShowAndMove()
        {
            var registry = CommandRegistry.CreateDefault();

            Assert.IsTrue(registry.TryCreate("show", "mc #happy left", out Command show));
            Assert.IsInstanceOf<ShowActorCommand>(show);
            Assert.IsTrue(registry.TryCreate("move", "mc to right in 1", out Command move));
            Assert.IsInstanceOf<MoveActorCommand>(move);
        }
    }
}
