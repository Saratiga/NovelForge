using NUnit.Framework;
using UnityEngine;

namespace NovelForge.Editor.Tests
{
    public class NovelCommandDependencyTests
    {
        // SessionState is empty in an Asset Import Worker, so each worker would ask for a Refresh of its own.
        [Test]
        public void AnImportWorker_AsksForNoRefresh()
        {
            int refreshes = 0;

            NovelCommandDependency.Register(isImportWorker: true, Hash128.Compute("worker test"), () => refreshes++);

            Assert.That(refreshes, Is.EqualTo(0));
        }
    }
}
