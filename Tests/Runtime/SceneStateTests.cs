using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class SceneStateTests
    {
        private static StoryContext Run(string source)
        {
            var context = new StoryContext
            {
                Dialogue = new RecordingDialoguePresenter(),
                Actors = new RecordingActorPresenter(),
                Backgrounds = new RecordingBackgroundPresenter(),
                Audio = new RecordingAudioPresenter(),
            };
            var playback = new PlaybackController(new ScriptCompiler().Compile(source), context);
            CoroutineTestUtil.RunToCompletion(playback.RunAll());
            return context;
        }

        [Test]
        public void Replay_WithoutMusic_DoesNotTouchTheMusic()
        {
            var audio = new RecordingAudioPresenter();
            var context = new StoryContext { Audio = audio };
            context.Scene.Music = "rain";

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context, null, includeMusic: false));
            Assert.IsEmpty(audio.MusicCalls);

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));
            CollectionAssert.AreEqual(new[] { "rain" }, audio.MusicCalls);
        }

        [Test]
        public void Bg_SetsBackgroundAndClearsCg()
        {
            SceneState scene = Run("cg sunset\nbg room\n").Scene;

            Assert.AreEqual("room", scene.Background);
            Assert.IsNull(scene.Cg);
        }

        [Test]
        public void Cg_SetsCg()
        {
            Assert.AreEqual("sunset", Run("bg room\ncg sunset\n").Scene.Cg);
        }

        [Test]
        public void CgHide_ClearsCgAndKeepsBackground()
        {
            SceneState scene = Run("bg room\ncg sunset\ncg hide\n").Scene;

            Assert.IsNull(scene.Cg);
            Assert.AreEqual("room", scene.Background);
        }

        [Test]
        public void Replay_AfterCgHide_DoesNotShowCg()
        {
            StoryContext played = Run("bg room\ncg sunset\ncg hide\n");
            var recorder = new OrderRecordingPresenter();
            var context = new StoryContext { Backgrounds = recorder };
            context.Scene.CopyFrom(played.Scene);

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            CollectionAssert.AreEqual(new[] { "bg:room" }, recorder.Log);
        }

        [Test]
        public void Music_SetsMusic()
        {
            Assert.AreEqual("theme", Run("music theme\n").Scene.Music);
        }

        [Test]
        public void SayLine_WithEmotion_SetsActorAtPosition()
        {
            ActorState actor = Run("Alice: hi #happy left\n").Scene.Actors["Alice"];

            Assert.AreEqual("Alice", actor.CharacterId);
            Assert.AreEqual("happy", actor.Emotion);
            Assert.AreEqual(0.22f, actor.X, 0.0001f);
        }

        [Test]
        public void SayLine_WithoutPosition_StandsAtCenter()
        {
            Assert.AreEqual(0.5f, Run("Alice: hi #happy\n").Scene.Actors["Alice"].X, 0.0001f);
        }

        [Test]
        public void Hide_RemovesOnlyTheActorAtThatPreset()
        {
            SceneState scene = Run("Alice: hi #happy left\nBob: yo #sad right\nhide left\n").Scene;

            CollectionAssert.AreEquivalent(new[] { "Bob" }, scene.Actors.Keys);
        }

        [Test]
        public void HideAll_RemovesEveryActorIncludingUnpositioned()
        {
            SceneState scene = Run("Alice: hi #happy left\nBob: yo #sad\nhide all\n").Scene;

            CollectionAssert.IsEmpty(scene.Actors);
        }

        [Test]
        public void Replay_AfterHide_DoesNotShowHiddenActor()
        {
            StoryContext played = Run("Alice: hi #happy left\nBob: yo #sad right\nhide left\n");
            var recorder = new OrderRecordingPresenter();
            var context = new StoryContext { Actors = recorder };
            context.Scene.CopyFrom(played.Scene);

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            CollectionAssert.AreEqual(new[] { "actor:Bob:sad" }, recorder.Log);
        }

        [Test]
        public void SayLine_WithoutEmotion_LeavesActorsUnchanged()
        {
            CollectionAssert.IsEmpty(Run("Alice: hi left\n").Scene.Actors);
        }

        [Test]
        public void CopyFrom_IsDeep()
        {
            var source = new SceneState { Background = "room" };
            source.Actors["left"] = new ActorState { CharacterId = "Alice", Emotion = "happy" };
            var copy = new SceneState();

            copy.CopyFrom(source);
            source.Actors["left"].Emotion = "sad";
            source.Background = "street";

            Assert.AreEqual("room", copy.Background);
            Assert.AreEqual("happy", copy.Actors["left"].Emotion);
        }

        [Test]
        public void Replay_CallsPresentersInOrder_BgThenCgThenMusicThenActors()
        {
            var recorder = new OrderRecordingPresenter();
            var context = new StoryContext { Backgrounds = recorder, Audio = recorder, Actors = recorder };
            context.Scene.Background = "room";
            context.Scene.Cg = "sunset";
            context.Scene.Music = "theme";
            context.Scene.Actors["Alice"] = new ActorState { CharacterId = "Alice", Emotion = "happy", X = 0.22f };
            context.Scene.Actors["Bob"] = new ActorState { CharacterId = "Bob", Emotion = "sad" };

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            // Equal Z: the character id breaks the tie, so the replay order is stable.
            CollectionAssert.AreEqual(
                new[] { "bg:room", "cg:sunset", "music:theme", "actor:Alice:happy", "actor:Bob:sad" },
                recorder.Log);
        }

        [Test]
        public void Replay_WithDetachedRunner_HandsMusicOffInsteadOfWaiting()
        {
            var recorder = new OrderRecordingPresenter();
            var context = new StoryContext { Backgrounds = recorder, Audio = recorder, Actors = recorder };
            context.Scene.Background = "room";
            context.Scene.Music = "theme";
            context.Scene.Actors["Alice"] = new ActorState { CharacterId = "Alice", Emotion = "happy" };
            var detached = new System.Collections.Generic.List<System.Collections.IEnumerator>();

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context, detached.Add));

            CollectionAssert.AreEqual(new[] { "bg:room", "actor:Alice:happy" }, recorder.Log);
            Assert.AreEqual(1, detached.Count);
            CoroutineTestUtil.RunToCompletion(detached[0]);
            Assert.AreEqual("music:theme", recorder.Log[2]);
        }

        [Test]
        public void CopyFrom_NullActorsOrEntries_DoesNotThrow()
        {
            var withNullEntry = new SceneState { Background = "room" };
            withNullEntry.Actors["left"] = null;
            var withNullActors = new SceneState { Actors = null };
            var scene = new SceneState();

            Assert.DoesNotThrow(() => scene.CopyFrom(withNullEntry));
            Assert.AreEqual("room", scene.Background);
            CollectionAssert.IsEmpty(scene.Actors);
            Assert.DoesNotThrow(() => scene.CopyFrom(withNullActors));
            CollectionAssert.IsEmpty(scene.Actors);
        }

        [Test]
        public void Replay_EmptyScene_CallsNothing()
        {
            var recorder = new OrderRecordingPresenter();
            var context = new StoryContext { Backgrounds = recorder, Audio = recorder, Dialogue = recorder };

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            CollectionAssert.IsEmpty(recorder.Log);
        }

        [Test]
        public void Replay_NullPresenters_SkipsWithoutError()
        {
            var context = new StoryContext();
            context.Scene.Background = "room";
            context.Scene.Cg = "sunset";
            context.Scene.Music = "theme";
            context.Scene.Actors["left"] = new ActorState { CharacterId = "Alice", Emotion = "happy" };

            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context)));
        }

        [Test]
        public void CopyFrom_Null_ClearsAll()
        {
            var scene = new SceneState { Background = "room", Cg = "sunset", Music = "theme" };
            scene.Actors["left"] = new ActorState { CharacterId = "Alice", Emotion = "happy" };

            scene.CopyFrom(null);

            Assert.IsNull(scene.Background);
            Assert.IsNull(scene.Cg);
            Assert.IsNull(scene.Music);
            CollectionAssert.IsEmpty(scene.Actors);
        }

        [Test]
        public void MusicStop_ClearsMusic()
        {
            Assert.IsNull(Run("music theme\nmusic stop\n").Scene.Music);
        }

        [Test]
        public void Narration_LeavesActorsUnchanged()
        {
            SceneState scene = Run("Alice: hi #happy left\n> Silence.\n").Scene;

            CollectionAssert.AreEquivalent(new[] { "Alice" }, scene.Actors.Keys);
        }

        [Test]
        public void CopyFrom_CopiesActorTransformsDetached()
        {
            var source = new SceneState();
            source.Actors["alice"] = new ActorState { CharacterId = "alice", Emotion = "happy", X = 0.3f, Y = 0.1f, Scale = 1.5f, Z = 2 };

            var copy = new SceneState();
            copy.CopyFrom(source);
            source.Actors["alice"].X = 0.9f;

            Assert.AreEqual(0.3f, copy.Actors["alice"].X, 0.0001f);
            Assert.AreEqual(0.1f, copy.Actors["alice"].Y, 0.0001f);
            Assert.AreEqual(1.5f, copy.Actors["alice"].Scale, 0.0001f);
            Assert.AreEqual(2, copy.Actors["alice"].Z);
        }
    }
}
