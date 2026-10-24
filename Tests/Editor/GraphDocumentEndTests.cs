using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class GraphDocumentEndTests
    {
        private const string Source = "label start\n> A\nend good\nlabel next\n> B\n";

        [Test]
        public void EndBlockDoesNotFallThrough()
        {
            GraphDocument document = GraphDocumentParser.Parse(Source);

            Assert.That(document.GetFallThroughTarget(0), Is.Null);
            Assert.That(document.GetUnreachableLabels(), Does.Contain("next"));
            Assert.That(document.Nodes[0].EndsInEnd, Is.True);
        }

        [Test]
        public void EndSurvivesFormatterRoundTrip()
        {
            string formatted = GraphDocumentFormatter.Serialize(GraphDocumentParser.Parse(Source));

            StringAssert.Contains("end good", formatted);
        }
    }
}
