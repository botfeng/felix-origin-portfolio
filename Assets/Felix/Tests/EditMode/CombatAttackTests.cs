using System;
using Felix.Core.Combat;
using Felix.Core.Movement;
using NUnit.Framework;

namespace Felix.Tests.EditMode
{
    public sealed class CombatAttackTests
    {
        private static readonly AttackSpec Strike = new(DamageType.Slash, 20f, 0.125f, 0.125f, 0.25f);
        private static readonly Action NoQuery = () => { };

        [Test]
        public void CombatantStartsAtFullHealthWithItsOwnIdentity()
        {
            Combatant first = NewCombatant();
            Combatant second = NewCombatant();
            Assert.AreNotEqual(Guid.Empty, first.Id);
            Assert.AreNotEqual(first.Id, second.Id);
            Assert.That(first.CurrentHealth, Is.EqualTo(first.MaximumHealth));
            Assert.That(first.CurrentHealth, Is.EqualTo(60f));
            Assert.IsFalse(first.IsDead);
        }

        [TestCase(0f)]
        [TestCase(-2f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidMaximumHealthCannotCreateCombatant(float health)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => NewCombatant(CombatFaction.Player, health));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidDamageCannotStartOrMutateCombat(float damage)
        {
            var attack = new CombatAttack(NewCombatant());
            Combatant target = NewCombatant(CombatFaction.Hostile);
            Assert.IsFalse(attack.TryStart(new AttackSpec(DamageType.Fire, damage, 0f, 0.25f, 0f),
                CharacterMovementState.Idle));
            Assert.AreEqual(AttackPhase.Idle, attack.Phase);
            Assert.AreEqual(HitOutcome.Inactive, attack.RegisterHit(target).Outcome);
            Assert.That(target.CurrentHealth, Is.EqualTo(60f));
        }

        [Test]
        public void BaseDamageClampsLethalDamageAndPublishesHitAndDeathOnce()
        {
            Combatant source = NewCombatant();
            Combatant target = NewCombatant(CombatFaction.Hostile, 25f);
            var attack = new CombatAttack(source);
            int hits = 0;
            int deaths = 0;
            target.Hit += result =>
            {
                hits++;
                Assert.That(target.CurrentHealth, Is.EqualTo(result.After));
            };
            target.Died += result =>
            {
                deaths++;
                Assert.IsTrue(target.IsDead);
                Assert.AreEqual(2, hits);
                Assert.IsTrue(result.WasFatal);
            };

            DamageResult first = CompleteHit(attack, target);
            Assert.AreEqual(HitOutcome.Applied, first.Outcome);
            Assert.AreEqual(source.Id, first.SourceId);
            Assert.AreEqual(target.Id, first.TargetId);
            Assert.AreEqual(DamageType.Slash, first.Type);
            Assert.That(first.Before, Is.EqualTo(25f));
            Assert.That(first.AppliedDamage, Is.EqualTo(20f));
            Assert.That(first.After, Is.EqualTo(5f));
            Assert.IsFalse(first.WasFatal);
            Assert.AreEqual(0, deaths);

            DamageResult lethal = CompleteHit(attack, target);
            Assert.That(lethal.AppliedDamage, Is.EqualTo(5f));
            Assert.That(lethal.After, Is.Zero);
            Assert.IsTrue(lethal.WasFatal);
            Assert.AreEqual(HitOutcome.DeadTarget, CompleteHit(attack, target).Outcome);
            Assert.That(target.CurrentHealth, Is.Zero);
            Assert.AreEqual(2, hits);
            Assert.AreEqual(1, deaths);
        }

        [Test]
        public void AnAttackRejectsSelfAlliesAndNeutralsWithoutConsumingAHit()
        {
            Combatant source = NewCombatant();
            Combatant ally = NewCombatant();
            Combatant neutral = NewCombatant(CombatFaction.Neutral);
            Combatant enemy = NewCombatant(CombatFaction.Hostile);
            var attack = new CombatAttack(source);
            Assert.IsTrue(attack.TryStart(Strike, CharacterMovementState.Move));
            attack.Tick(0.125f, CharacterMovementState.Move, () =>
            {
                Assert.AreEqual(HitOutcome.SelfHit, attack.RegisterHit(source).Outcome);
                Assert.AreEqual(HitOutcome.SelfHit, attack.RegisterHit(new Combatant(source.Id, CombatFaction.Hostile, 60f)).Outcome);
                Assert.AreEqual(HitOutcome.NonHostile, attack.RegisterHit(ally).Outcome);
                Assert.AreEqual(HitOutcome.NonHostile, attack.RegisterHit(neutral).Outcome);
                Assert.AreEqual(HitOutcome.Applied, attack.RegisterHit(enemy).Outcome);
            });
            Assert.That(source.CurrentHealth, Is.EqualTo(60f));
            Assert.That(ally.CurrentHealth, Is.EqualTo(60f));
            Assert.That(neutral.CurrentHealth, Is.EqualTo(60f));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(40f));
        }

        [Test]
        public void ReentrantAndLaterContactsWithTheSameTargetApplyOnlyOncePerAttack()
        {
            Combatant target = NewCombatant(CombatFaction.Hostile);
            var attack = new CombatAttack(NewCombatant());
            HitOutcome nested = default;
            target.Hit += _ => nested = attack.RegisterHit(target).Outcome;
            Assert.IsTrue(attack.TryStart(Strike, CharacterMovementState.Idle));
            Guid firstAttack = attack.InstanceId;
            attack.Tick(0.125f, CharacterMovementState.Idle,
                () => Assert.AreEqual(HitOutcome.Applied, attack.RegisterHit(target).Outcome));
            Assert.AreEqual(HitOutcome.Duplicate, nested);
            attack.Tick(0.0625f, CharacterMovementState.Idle,
                () => Assert.AreEqual(HitOutcome.Duplicate, attack.RegisterHit(target).Outcome));
            Assert.That(target.CurrentHealth, Is.EqualTo(40f));

            attack.Tick(1f, CharacterMovementState.Idle, NoQuery);
            DamageResult second = CompleteHit(attack, target);
            Assert.AreNotEqual(firstAttack, second.AttackInstanceId);
            Assert.That(second.After, Is.EqualTo(20f));
        }

        [Test]
        public void AttackWindowsGateHitsAndRequestsAndStillSampleDuringALongFrame()
        {
            var attack = new CombatAttack(NewCombatant());
            Combatant target = NewCombatant(CombatFaction.Hostile);
            int samples = 0;
            Action query = () =>
            {
                samples++;
                Assert.AreEqual(AttackPhase.Active, attack.Phase);
                attack.RegisterHit(target);
            };
            Assert.IsTrue(attack.TryStart(Strike, CharacterMovementState.Idle));
            Assert.AreEqual(AttackPhase.Windup, attack.Phase);
            Assert.AreEqual(HitOutcome.Inactive, attack.RegisterHit(target).Outcome);
            attack.Tick(0.0625f, CharacterMovementState.Idle, query);
            Assert.That(samples, Is.Zero);
            attack.Tick(0.0625f, CharacterMovementState.Idle, query);
            Assert.AreEqual(AttackPhase.Active, attack.Phase);
            Assert.IsFalse(attack.TryStart(Strike, CharacterMovementState.Idle));
            attack.Tick(0.125f, CharacterMovementState.Idle, query);
            Assert.AreEqual(AttackPhase.Recovery, attack.Phase);
            Assert.AreEqual(HitOutcome.Inactive, attack.RegisterHit(target).Outcome);
            Assert.IsFalse(attack.TryStart(Strike, CharacterMovementState.Idle));
            attack.Tick(0.25f, CharacterMovementState.Idle, query);
            Assert.AreEqual(2, samples);
            Assert.AreEqual(AttackPhase.Idle, attack.Phase);
            Assert.That(target.CurrentHealth, Is.EqualTo(40f));

            Assert.IsTrue(attack.TryStart(Strike, CharacterMovementState.Idle));
            attack.Tick(1f, CharacterMovementState.Idle, query);
            Assert.AreEqual(3, samples);
            Assert.AreEqual(AttackPhase.Idle, attack.Phase);
            Assert.That(target.CurrentHealth, Is.EqualTo(20f));
        }

        [TestCase(CharacterMovementState.Dodge)]
        [TestCase(CharacterMovementState.Airborne)]
        public void DodgeOrAirborneCannotStartOrRetainAnAttack(CharacterMovementState blocked)
        {
            var attack = new CombatAttack(NewCombatant());
            Assert.IsFalse(attack.TryStart(Strike, blocked));
            Assert.IsTrue(attack.TryStart(Strike, CharacterMovementState.Move));
            attack.Tick(0.25f, blocked, () => Assert.Fail("Blocked movement must cancel the active query."));
            attack.Tick(1f, CharacterMovementState.Idle, () => Assert.Fail("A rejected attack cannot be buffered."));
            Assert.AreEqual(AttackPhase.Idle, attack.Phase);
        }

        [Test]
        public void DeathCancelsAnAttackAndPreventsLaterRequests()
        {
            Combatant source = NewCombatant(CombatFaction.Player, 20f);
            var attack = new CombatAttack(source);
            Assert.IsTrue(attack.TryStart(Strike, CharacterMovementState.Idle));
            var enemyAttack = new CombatAttack(NewCombatant(CombatFaction.Hostile));
            Assert.IsTrue(CompleteHit(enemyAttack, source).WasFatal);
            Assert.AreEqual(HitOutcome.DeadSource, attack.RegisterHit(NewCombatant(CombatFaction.Hostile)).Outcome);
            attack.Tick(0.25f, CharacterMovementState.Idle, () => Assert.Fail("A dead source cannot query."));
            Assert.AreEqual(AttackPhase.Idle, attack.Phase);
            Assert.IsFalse(attack.TryStart(Strike, CharacterMovementState.Idle));
        }

        [Test]
        public void DirectWeakPointUsesTheSameHitRegistryAndRejectsInvalidMultipliers()
        {
            var source = NewCombatant();
            var target = NewCombatant(CombatFaction.Hostile,100f);
            var swing = new CombatHitSequence(source);
            Assert.AreEqual(HitOutcome.InvalidHit,swing.RegisterHit(target,new CombatHit(0,0,DamageType.Slash,20,false,float.NaN)).Outcome);
            var hit = swing.RegisterHit(target,new CombatHit(0,0,DamageType.Slash,20,false,1.5f));
            Assert.AreEqual(30f,hit.AppliedDamage);
            Assert.AreEqual(1.5f,hit.WeakPointMultiplier);
            Assert.AreEqual(HitOutcome.Duplicate,swing.RegisterHit(target,new CombatHit(0,0,DamageType.Slash,20)).Outcome);
            Assert.AreEqual(20f,swing.RegisterHit(target,new CombatHit(1,1,DamageType.Slash,20)).AppliedDamage);
        }

        private static Combatant NewCombatant(CombatFaction faction = CombatFaction.Player, float hp = 60f)
        {
            return new Combatant(Guid.NewGuid(), faction, hp);
        }

        private static DamageResult CompleteHit(CombatAttack attack, Combatant target)
        {
            Assert.IsTrue(attack.TryStart(Strike, CharacterMovementState.Idle));
            DamageResult result = default;
            attack.Tick(1f, CharacterMovementState.Idle, () => result = attack.RegisterHit(target));
            return result;
        }
    }
}
