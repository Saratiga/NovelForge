using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ActorPlacementTests
    {
        [Test]
        public void ForPosition_PresetsMapToClassicSlotFractions()
        {
            Assert.AreEqual(0.22f, ActorPlacement.ForPosition("left").X.Value, 0.0001f);
            Assert.AreEqual(0.5f, ActorPlacement.ForPosition("center").X.Value, 0.0001f);
            Assert.AreEqual(0.78f, ActorPlacement.ForPosition("right").X.Value, 0.0001f);
            Assert.IsNull(ActorPlacement.ForPosition(null));
            Assert.IsNull(ActorPlacement.ForPosition("above"));
        }

        [Test]
        public void ApplyTo_OnlySetFieldsOverrideTheState()
        {
            var state = new ActorState { CharacterId = "alice", X = 0.3f, Scale = 1.5f };
            new ActorPlacement { Y = 0.2f, Z = 4 }.ApplyTo(state);

            Assert.AreEqual(0.3f, state.X, "X not in the placement stays");
            Assert.AreEqual(0.2f, state.Y);
            Assert.AreEqual(1.5f, state.Scale, "Scale not in the placement stays");
            Assert.AreEqual(4, state.Z);
        }

        [Test]
        public void IsEmpty_TrueOnlyWithoutAnyField()
        {
            Assert.IsTrue(new ActorPlacement().IsEmpty);
            Assert.IsFalse(new ActorPlacement { Scale = 1f }.IsEmpty);
        }
    }
}
