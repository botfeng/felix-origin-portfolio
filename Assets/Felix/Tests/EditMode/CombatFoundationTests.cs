using System;
using System.Collections.Generic;
using Felix.Core.Combat;
using Felix.Core.Movement;
using NUnit.Framework;

namespace Felix.Tests.EditMode
{
    public sealed class CombatFoundationTests
    {
        [Test]
        public void MultiHitRegistryDeduplicatesByTargetIndexWindowAndExecution()
        {
            var source = Actor(CombatFaction.Player);
            var first = Actor(CombatFaction.Hostile);
            var second = Actor(CombatFaction.Hostile);
            var sequence = new CombatHitSequence(source);
            var initial = new CombatHit(0, 0, DamageType.Slash, 10f);

            DamageResult opening = sequence.RegisterHit(first, initial);
            Assert.AreEqual(sequence.Id, opening.AttackInstanceId);
            Assert.AreEqual(HitOutcome.Duplicate, sequence.RegisterHit(first, initial).Outcome);
            Assert.AreEqual(HitOutcome.Applied, sequence.RegisterHit(second, initial).Outcome);
            DamageResult laterIndex = sequence.RegisterHit(first, new CombatHit(1, 0, DamageType.Slash, 5f));
            DamageResult laterWindow = sequence.RegisterHit(first, new CombatHit(0, 1, DamageType.Slash, 5f));
            Assert.AreEqual(sequence.Id, laterIndex.AttackInstanceId);
            Assert.AreEqual(1, laterIndex.HitIndex);
            Assert.AreEqual(1, laterWindow.HitWindow);
            Assert.That(first.CurrentHealth, Is.EqualTo(40f));
            Assert.That(second.CurrentHealth, Is.EqualTo(50f));

            sequence.Close();
            Assert.AreEqual(HitOutcome.Inactive, sequence.RegisterHit(first, initial).Outcome);
            Assert.AreNotEqual(sequence.Id, new CombatHitSequence(source).RegisterHit(first, initial).AttackInstanceId);
            Assert.That(first.CurrentHealth, Is.EqualTo(30f));
        }

        [Test]
        public void InvalidHitAndProtectedTargetDoNotConsumeAValidRegistration()
        {
            var attacker = Actor(CombatFaction.Player);
            var target = Actor(CombatFaction.Hostile);
            var sequence = new CombatHitSequence(attacker);
            var valid = new CombatHit(1, 1, DamageType.Pierce, 8f);
            Assert.AreEqual(HitOutcome.InvalidHit,
                sequence.RegisterHit(target, new CombatHit(1, 1, DamageType.Pierce, float.NaN)).Outcome);
            Assert.AreEqual(HitOutcome.InvalidHit,
                sequence.RegisterHit(target, new CombatHit(-1, 1, DamageType.Pierce, 8f)).Outcome);

            var immunity = new CombatStatusSpec("test-protection", 1f, CombatStatusFlags.BlockIncomingHits);
            Assert.IsTrue(target.Statuses.TryApply(target, immunity));
            Assert.AreEqual(HitOutcome.Protected, sequence.RegisterHit(target, valid).Outcome);
            Assert.That(target.CurrentHealth, Is.EqualTo(60f));
            target.Statuses.Tick(1f);
            Assert.AreEqual(HitOutcome.Applied, sequence.RegisterHit(target, valid).Outcome);
            Assert.That(target.CurrentHealth, Is.EqualTo(52f));
        }

        [Test]
        public void PeriodicStatusCatchesUpOncePerTickAndExpiresWithoutReplaying()
        {
            var source = Actor(CombatFaction.Player);
            var target = Actor(CombatFaction.Hostile);
            var damage = new PeriodicCombatDamage(0.1f, DamageType.Fire, 3f);
            var burn = new CombatStatusSpec("test-periodic", 0.5f, CombatStatusFlags.None, damage);
            var hits = new List<DamageResult>();
            var events = new List<string>();
            target.Hit += hits.Add;
            target.Statuses.Applied += spec => events.Add("applied " + spec.Id);
            target.Statuses.Removed += spec => events.Add("removed " + spec.Id);

            Assert.IsTrue(target.Statuses.TryApply(source, burn));
            Assert.IsFalse(target.Statuses.TryApply(source, burn));
            target.Statuses.Tick(float.NaN);
            target.Statuses.Tick(0.21f);
            Assert.That(hits.Count, Is.EqualTo(2));
            target.Statuses.Tick(1f);
            target.Statuses.Tick(1f);
            Assert.That(target.CurrentHealth, Is.EqualTo(45f));
            Assert.That(hits.Count, Is.EqualTo(5));
            for (int i = 0; i < hits.Count; i++)
            {
                Assert.AreEqual(i + 1, hits[i].HitIndex);
                Assert.AreEqual(hits[0].AttackInstanceId, hits[i].AttackInstanceId);
                Assert.AreEqual(source.Id, hits[i].SourceId);
            }
            CollectionAssert.AreEqual(new[] { "applied test-periodic", "removed test-periodic" }, events);
            Assert.IsFalse(target.Statuses.HasStatus(burn.Id));
        }

        [Test]
        public void StatusInterruptsWindupAndRetiredEntitiesCannotResumeOldHits()
        {
            var source = Actor(CombatFaction.Player);
            var target = Actor(CombatFaction.Hostile);
            var attack = new CombatAttack(source);
            var strike = new AttackSpec(DamageType.Slash, 15f, 0.2f, 0.1f, 0.2f);
            Assert.IsTrue(attack.TryStart(strike, CharacterMovementState.Idle));
            var restricted = new CombatStatusSpec("test-attack-lock", 0.5f, CombatStatusFlags.BlockAttacks);
            Assert.IsTrue(source.Statuses.TryApply(source, restricted));
            attack.Tick(0.3f, CharacterMovementState.Idle, () => Assert.Fail("A cancelled windup cannot hit."));
            Assert.AreEqual(AttackPhase.Idle, attack.Phase);
            Assert.IsFalse(attack.TryStart(strike, CharacterMovementState.Idle));
            Assert.IsTrue(source.Statuses.TryRemove(restricted.Id));
            Assert.IsTrue(attack.TryStart(strike, CharacterMovementState.Idle));

            var oldSequence = new CombatHitSequence(source);
            source.Retire();
            Assert.AreEqual(HitOutcome.Inactive,
                oldSequence.RegisterHit(target, new CombatHit(0, 0, DamageType.Slash, 15f)).Outcome);
            Assert.That(target.CurrentHealth, Is.EqualTo(60f));
        }

        [Test]
        public void SharedEffectQueueBlocksDirectReentryCyclesAndFurtherEffectsAtDepthLimit()
        {
            var effects = new CombatEffectQueue(2);
            var source = Actor(CombatFaction.Player, effects);
            var target = Actor(CombatFaction.Hostile, effects);
            var otherSource = Actor(CombatFaction.Player, effects);
            var secondary = Actor(CombatFaction.Hostile, effects);
            var hit = new CombatHit(0, 0, DamageType.Slash, 10f);
            var followUp = new CombatHitSequence(otherSource);
            var events = new List<string>();

            target.Hit += root =>
            {
                Assert.AreEqual(0, root.ChainDepth);
                Assert.AreEqual(HitOutcome.Reentrant, followUp.RegisterHit(secondary, hit).Outcome);
                Assert.IsTrue(effects.TryEnqueue("test-response", () =>
                {
                    DamageResult next = followUp.RegisterHit(secondary, hit);
                    Assert.AreEqual(1, next.ChainDepth);
                    events.Add("response returned");
                }));
                events.Add("root handled");
            };
            secondary.Hit += _ =>
            {
                events.Add("follow-up hit");
                Assert.IsFalse(effects.TryEnqueue("test-response", () => Assert.Fail("Cycle")));
                Assert.IsTrue(effects.TryEnqueue("test-leaf", () =>
                {
                    Assert.AreEqual(2, effects.CurrentDepth);
                    Assert.IsFalse(effects.TryEnqueue("test-unrelated", () => Assert.Fail("Depth limit")));
                    events.Add("leaf executed");
                }));
            };

            Assert.IsFalse(effects.TryEnqueue("test-outside", () => Assert.Fail("Outside dispatch")));
            Assert.AreEqual(HitOutcome.Applied, new CombatHitSequence(source).RegisterHit(target, hit).Outcome);
            CollectionAssert.AreEqual(new[] { "root handled", "follow-up hit", "response returned", "leaf executed" }, events);
            Assert.That(secondary.CurrentHealth, Is.EqualTo(50f));
            Assert.AreEqual(0, effects.CurrentDepth);
        }

        [Test]
        public void DelayedStatusTicksRetainTheOriginOfTheEffectThatAppliedThem()
        {
            var effects = new CombatEffectQueue(2);
            var source = Actor(CombatFaction.Player, effects);
            var target = Actor(CombatFaction.Hostile, effects);
            var tickSpec = new PeriodicCombatDamage(0.125f, DamageType.Fire, 4f);
            var mark = new CombatStatusSpec("test-delayed", 0.25f, CombatStatusFlags.None, tickSpec);
            int leaves = 0;
            target.Hit += result =>
            {
                if (result.Type == DamageType.Slash)
                {
                    Assert.IsTrue(effects.TryEnqueue("test-mark", () => Assert.IsTrue(target.Statuses.TryApply(source, mark))));
                    return;
                }

                Assert.AreEqual(1, result.ChainDepth);
                Assert.IsFalse(effects.TryEnqueue("test-mark", () => Assert.Fail("Delayed cycle")));
                Assert.IsTrue(effects.TryEnqueue("test-leaf", () => leaves++));
            };

            new CombatHitSequence(source).RegisterHit(target, new CombatHit(0, 0, DamageType.Slash, 3f));
            Assert.IsTrue(target.Statuses.HasStatus(mark.Id));
            target.Statuses.Tick(0.25f);
            Assert.AreEqual(2, leaves);
            Assert.That(target.CurrentHealth, Is.EqualTo(49f));
            Assert.IsFalse(target.Statuses.HasStatus(mark.Id));
            Assert.AreEqual(0, effects.CurrentDepth);
        }

        private static Combatant Actor(CombatFaction faction, CombatEffectQueue effects = null) =>
            new(Guid.NewGuid(), faction, 60f, effects);
    }
}
