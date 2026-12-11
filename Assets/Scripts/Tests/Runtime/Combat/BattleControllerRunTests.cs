#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;
using Frankie.Combat;
using Frankie.Stats;

namespace Frankie.Tests
{
    public class BattleControllerRunTests
    {
        // Tested:
        //  - BattleController.AttemptToRun - a failed run adds no cooldown to a dead party member (living members still get it)
        //  - BattleController.AttemptToRun - a dead member's frozen cooldown doesn't block a later run, whether from a failed run or from dying mid-cooldown
        //  - BattleController.AttemptToRun - an all-dead party can't run
        // Not Tested:
        //  - Living-only party speed / level averages - every combatant shares one character here, so the averages can't differ
        // Test Details:
        //  - Party + enemy are staged straight onto the BattleMat (CombatTestBuilders.StageBattle), all from one character so the base run chance is 0.5
        //  - The roll is pinned via a Random seed:  >= 0.99 always fails (chance 0.5 + 0.15 per prior failed run), < 0.01 always escapes

        // Const (note that character names are necessarily string ref and brittle, must be updated w/ project layout/re-configuration)
        private const string _characterName = "Frankie";
        private const float _failingRoll = 0.99f;
        private const float _escapingRoll = 0.01f;
        private const float _deathCooldown = 5f;

        // State
        private PlayerStateRig rig;
        private readonly TestObjectTracker tracker = new();
        private BattleController battleController;
        private CombatParticipant livingMember;
        private CombatParticipant deadMember;
        private Random.State randomState;

        #region Setup
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            randomState = Random.state; // PinRoll reseeds the global Random
            rig = new PlayerStateRig();
            yield return rig.Build();

            CharacterProperties character = PartyTestBuilders.LoadCharacter(_characterName);
            Assert.IsNotNull(character, $"Missing project character '{_characterName}'");
            Progression progression = PartyTestBuilders.LoadProjectProgression();
            livingMember = tracker.BuildCombatParticipant(character, progression);
            deadMember = tracker.BuildCombatParticipant(character, progression);
            CombatParticipant enemy = tracker.BuildCombatParticipant(character, progression);
            yield return null;

            battleController = CombatTestBuilders.SpawnBattleController();
            yield return null;
            battleController.StageBattle(new[] { livingMember, deadMember }, new[] { enemy });

            livingMember.SetCooldown(0f);
            deadMember.SetCooldown(0f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            tracker.DestroyAll();
            yield return rig.TearDown();
            Random.state = randomState;
        }
        #endregion

        #region Helpers
        private static void PinRoll(bool escape)
        {
            for (int seed = 0; seed < 10000; seed++)
            {
                Random.InitState(seed);
                float roll = Random.value;
                if (escape ? roll >= _escapingRoll : roll < _failingRoll) { continue; }
                Random.InitState(seed);
                return;
            }
            Assert.Fail("No seed found for the pinned roll");
        }

        private void KillDeadMember(float cooldownAtDeath)
        {
            deadMember.SetCooldown(cooldownAtDeath);
            deadMember.SelfImplode(true);
            Assert.IsTrue(deadMember.IsDead());
        }

        private void FailRun()
        {
            PinRoll(false);
            Assert.IsFalse(battleController.AttemptToRun(), "Pinned roll should fail the run");
        }
        #endregion

        #region Tests
        [Test]
        public void AttemptToRun_FailedWithDeadMember_AddsCooldownToLivingOnly()
        {
            KillDeadMember(0f);

            FailRun();

            Assert.IsTrue(livingMember.IsInCooldown(), "Living member should take the run-fail cooldown");
            Assert.IsFalse(deadMember.IsInCooldown(), "Dead member's cooldown never ticks, so it must not take run-fail cooldown");
        }

        [Test]
        public void AttemptToRun_AfterFailedRunWithDeadMember_IsNotBlocked()
        {
            KillDeadMember(0f);
            FailRun();
            livingMember.SetCooldown(0f); // Living member's run-fail cooldown has run out

            PinRoll(true);

            Assert.IsTrue(battleController.AttemptToRun(), "Dead member should not block the next run");
        }

        [Test]
        public void AttemptToRun_MemberDiedInCooldown_IsNotBlocked()
        {
            KillDeadMember(_deathCooldown);
            Assert.IsTrue(deadMember.IsInCooldown());

            PinRoll(true);

            Assert.IsTrue(battleController.AttemptToRun(), "Dead member's frozen cooldown should not block running");
        }

        [Test]
        public void AttemptToRun_AllPartyDead_Fails()
        {
            KillDeadMember(0f);
            livingMember.SelfImplode(true);

            PinRoll(true);

            Assert.IsFalse(battleController.AttemptToRun());
        }
        #endregion
    }
}
#endif
