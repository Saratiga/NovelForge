using System.IO;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class SaveV4MigrationTests
    {
        private string _directory;
        private JsonSaveStorage _storage;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeV4Tests-" + TestContext.CurrentContext.Test.ID);
            Directory.CreateDirectory(_directory);
            _storage = new JsonSaveStorage(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, true);
        }

        [Test]
        public void Load_V3Save_ActorsBecomeCharacterKeyedWithTransforms()
        {
            File.WriteAllText(Path.Combine(_directory, "slot1.json"),
                "{\"SchemaVersion\":3,\"ScriptId\":\"story\",\"Position\":{\"Label\":null,\"Offset\":0}," +
                "\"Scene\":{\"Actors\":{" +
                "\"left\":{\"CharacterId\":\"alice\",\"Emotion\":\"happy\"}," +
                "\"\":{\"CharacterId\":\"bob\",\"Emotion\":\"sad\"}" +
                "}}}");

            SaveLoadResult result = _storage.Load("slot1");

            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            Assert.AreEqual(JsonSaveStorage.CurrentSchemaVersion, result.Data.SchemaVersion);
            Assert.AreEqual(2, result.Data.Scene.Actors.Count);
            Assert.AreEqual(0.22f, result.Data.Scene.Actors["alice"].X, 0.0001f);
            Assert.AreEqual(0f, result.Data.Scene.Actors["alice"].Y, 0.0001f);
            Assert.AreEqual(1f, result.Data.Scene.Actors["alice"].Scale, 0.0001f);
            Assert.AreEqual(0, result.Data.Scene.Actors["alice"].Z);
            Assert.AreEqual(0.5f, result.Data.Scene.Actors["bob"].X, 0.0001f,
                "the position-less actor defaults to centre");
        }

        [Test]
        public void Load_V3Save_SameCharacterInTwoSlots_KeepsTheLater()
        {
            File.WriteAllText(Path.Combine(_directory, "slot1.json"),
                "{\"SchemaVersion\":3,\"ScriptId\":\"story\",\"Position\":{\"Label\":null,\"Offset\":0}," +
                "\"Scene\":{\"Actors\":{" +
                "\"left\":{\"CharacterId\":\"alice\",\"Emotion\":\"happy\"}," +
                "\"right\":{\"CharacterId\":\"alice\",\"Emotion\":\"sad\"}" +
                "}}}");

            SaveLoadResult result = _storage.Load("slot1");

            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            Assert.AreEqual(1, result.Data.Scene.Actors.Count,
                "a character cannot stand in two places in v4");
            Assert.AreEqual(0.78f, result.Data.Scene.Actors["alice"].X, 0.0001f);
        }

        [Test]
        public void Load_V2Save_MigratesThroughToV4()
        {
            File.WriteAllText(Path.Combine(_directory, "slot1.json"),
                "{\"SchemaVersion\":2,\"ScriptId\":\"story\",\"Position\":{\"Label\":null,\"Offset\":0}," +
                "\"CallStack\":[]," +
                "\"Scene\":{\"Actors\":{\"right\":{\"CharacterId\":\"alice\",\"Emotion\":null}}}}");

            SaveLoadResult result = _storage.Load("slot1");

            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            Assert.AreEqual(JsonSaveStorage.CurrentSchemaVersion, result.Data.SchemaVersion);
            Assert.AreEqual(0.78f, result.Data.Scene.Actors["alice"].X, 0.0001f);
        }
    }
}
