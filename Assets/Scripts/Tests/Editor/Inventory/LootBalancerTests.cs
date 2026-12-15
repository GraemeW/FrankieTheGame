using NUnit.Framework;
using LowDefMustard.Utils;
using LowDefMustard.Utils.Tests;
using Frankie.Inventory;
using Frankie.Stats;

namespace Frankie.Tests.Editor
{
    public class LootBalancerTests
    {
        // Tested:
        //  - TryGetBalancer - one balancer per enemy type (reused across calls + copies sharing a character ID), separate types don't share credit, no CharacterProperties -> false + no balancer
        // Not Tested:
        //  - Balance strength (see ProbabilityBalancer tests)

        // State
        private readonly TestObjectTracker tracker = new();
        private LootBalancer lootBalancer;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            lootBalancer = tracker.CreateComponent<LootBalancer>("LootBalancerTests_Party");
        }

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private CharacterProperties CreateCharacter(string characterID) => tracker.Create<CharacterProperties>(characterID);
        #endregion

        #region Tests
        [Test]
        public void TryGetBalancer_SameSource_ReusesBalancer()
        {
            CharacterProperties slime = CreateCharacter("Slime");
            Assert.IsTrue(lootBalancer.TryGetBalancer(slime, out ProbabilityBalancer<string> first));
            Assert.IsTrue(lootBalancer.TryGetBalancer(slime, out ProbabilityBalancer<string> second));
            Assert.AreSame(first, second);
        }

        [Test]
        public void TryGetBalancer_CopyOfSameType_SharesBalancer()
        {
            // e.g. an Addressables copy of one enemy's CharacterProperties ~ same character ID
            Assert.IsTrue(lootBalancer.TryGetBalancer(CreateCharacter("Slime"), out ProbabilityBalancer<string> original));
            Assert.IsTrue(lootBalancer.TryGetBalancer(CreateCharacter("Slime"), out ProbabilityBalancer<string> copy));
            Assert.AreSame(original, copy);
        }

        [Test]
        public void TryGetBalancer_OtherSource_KeepsOwnCredit()
        {
            lootBalancer.TryGetBalancer(CreateCharacter("Slime"), out ProbabilityBalancer<string> slime);
            lootBalancer.TryGetBalancer(CreateCharacter("Goblin"), out ProbabilityBalancer<string> goblin);
            Assert.AreNotSame(slime, goblin);

            slime.TryRollAndCommit(new IObjectProbabilityPair<string>[] { new ObjectProbabilityPair<string>("potion", 1), new ObjectProbabilityPair<string>("ether", 1) }, out _);

            Assert.AreNotEqual(0f, slime.GetCredit("potion"));
            Assert.AreEqual(0f, goblin.GetCredit("potion"), "Grinding one enemy type leaves other types' odds alone");
        }

        [Test]
        public void TryGetBalancer_NoCharacterProperties_ReturnsFalse()
        {
            Assert.IsFalse(lootBalancer.TryGetBalancer(null, out ProbabilityBalancer<string> balancer));
            Assert.IsNull(balancer);
        }
        #endregion
    }
}
