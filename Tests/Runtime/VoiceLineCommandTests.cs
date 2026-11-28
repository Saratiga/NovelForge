using NUnit.Framework;
using UnityEngine;

namespace NovelForge.Runtime.Tests
{
    public class VoiceLineCommandTests
    {
        private RecordingAudioPresenter _audio;
        private RecordingDialoguePresenter _dialogue;

        [SetUp]
        public void SetUp()
        {
            _audio = new RecordingAudioPresenter();
            _dialogue = new RecordingDialoguePresenter();
        }

        private StoryContext Context(ReadingState reading = null) =>
            new() { Audio = _audio, Dialogue = _dialogue, Reading = reading };

        [Test]
        public void SayLine_WithAnId_PlaysTheVoiceAndPassesItsLength()
        {
            _audio.LineVoiceLength = 1.5f;
            var line = new SayLineCommand("alice", TextTemplate.Parse("Hi"), null, null, "line1");

            CoroutineTestUtil.RunToCompletion(line.Execute(Context(), null));

            Assert.That(_audio.LineVoiceCalls, Is.EqualTo(new[] { "line1" }));
            Assert.That(_dialogue.VoiceSeconds, Is.EqualTo(new[] { 1.5f }));
        }

        [Test]
        public void SayLine_WithoutAnId_EndsThePreviousLinesVoice()
        {
            var line = new SayLineCommand("alice", TextTemplate.Parse("Hi"), null, null, null);

            CoroutineTestUtil.RunToCompletion(line.Execute(Context(), null));

            Assert.That(_audio.LineVoiceCalls, Is.Empty);
            Assert.That(_audio.StopLineVoiceCount, Is.EqualTo(1));
            Assert.That(_dialogue.VoiceSeconds, Is.EqualTo(new[] { 0f }));
        }

        [Test]
        public void SayLine_InSkip_StartsNoVoice()
        {
            var reading = new ReadingState("story", null) { Mode = ReadingMode.Skip };
            var line = new SayLineCommand("alice", TextTemplate.Parse("Hi"), null, null, "line1");

            CoroutineTestUtil.RunToCompletion(line.Execute(Context(reading), null));

            Assert.That(_audio.LineVoiceCalls, Is.Empty);
            Assert.That(_audio.StopLineVoiceCount, Is.EqualTo(1));
        }
    }
}
