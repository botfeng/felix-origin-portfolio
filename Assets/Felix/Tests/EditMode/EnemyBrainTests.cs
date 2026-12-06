using Felix.Core.Combat;
using NUnit.Framework;

namespace Felix.Tests.EditMode
{
    public sealed class EnemyBrainTests
    {
        [Test]
        public void SensesTargetStopsToAttackAndMustReturnHomeBeforeReacquiring()
        {
            var brain = new EnemyBrain();
            Assert.AreEqual(EnemyState.Idle, brain.Decide(true, false, false, false, true, false));
            Assert.AreEqual(EnemyState.Chase, brain.Decide(true, true, false, false, true, false));
            Assert.AreEqual(EnemyState.Hit, brain.Decide(true, true, true, false, false, true));
            Assert.AreEqual(EnemyState.Attack, brain.Decide(true, true, true, false, false, false));
            Assert.AreEqual(EnemyState.Attack, brain.Decide(true, false, false, true, false, false));
            Assert.AreEqual(EnemyState.Return, brain.Decide(false, false, false, true, false, false));
            Assert.AreEqual(EnemyState.Return, brain.Decide(true, true, true, false, false, false));
            Assert.AreEqual(EnemyState.Idle, brain.Decide(true, true, true, false, true, false));
            brain.Die();
            Assert.AreEqual(EnemyState.Dead, brain.Decide(true, true, true, false, true, false));
        }

        [Test]
        public void OneDefeatSchedulesOneRespawnAndZeroDeltaDoesNotAdvance()
        {
            var timer = new EnemyRespawnTimer(15f);
            Assert.IsTrue(timer.Schedule());
            Assert.IsFalse(timer.Tick(0f));
            Assert.IsFalse(timer.Tick(14f));
            Assert.That(timer.Remaining, Is.EqualTo(1d));
            Assert.IsFalse(timer.Schedule());
            Assert.IsTrue(timer.Tick(1f));
            Assert.IsFalse(timer.Tick(15f));
            Assert.IsFalse(timer.IsPending);
            Assert.IsTrue(timer.Schedule());
        }
    }
}
