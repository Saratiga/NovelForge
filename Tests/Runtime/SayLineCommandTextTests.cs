using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class SayLineCommandTextTests
    {
        [Test]
        public void SayLine_WithAnEffect_RecordsHistoryWithoutMarkers()
        {
            var dialogue = new RecordingDialoguePresenter();
            var reading = new ReadingState("story", null);
            var context = new StoryContext { Dialogue = dialogue, Reading = reading };
            var line = new SayLineCommand("alice", TextTemplate.Parse("[wave]Hi[/wave]"), null, null, "greet");

            CoroutineTestUtil.RunToCompletion(line.Execute(context, null));

            Assert.That(dialogue.Calls, Has.Count.EqualTo(1));
            Assert.That(dialogue.Calls[0].text, Is.EqualTo("Hi"));
            Assert.That(reading.History, Has.Count.EqualTo(1));
            Assert.That(reading.History[0].Text, Is.EqualTo("Hi"));
        }
    }
}
