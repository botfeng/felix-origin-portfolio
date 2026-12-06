#nullable enable

using System;
using System.Collections.Generic;

namespace Felix.Core.Combat
{
    public readonly struct CombatHit
    {
        public CombatHit(int hitIndex, int hitWindow, DamageType type, float baseDamage, bool useAdventureScaling=false, float weakPointMultiplier=1f, bool canCrit=true)
        {
            HitIndex = hitIndex;
            HitWindow = hitWindow;
            Type = type;
            BaseDamage = baseDamage;
            UseAdventureScaling = useAdventureScaling;
            WeakPointMultiplier = weakPointMultiplier;
            CanCrit = canCrit;
        }

        public int HitIndex { get; }
        public int HitWindow { get; }
        public DamageType Type { get; }
        public float BaseDamage { get; }
        internal bool UseAdventureScaling { get; }
        public bool CanCrit { get; }
        public float WeakPointMultiplier { get; }

        internal bool IsValid => HitIndex >= 0 && HitWindow >= 0 &&
            Enum.IsDefined(typeof(DamageType), Type) && CombatNumbers.IsPositive(BaseDamage) &&
            WeakPointMultiplier >= 1f && CombatNumbers.IsPositive(WeakPointMultiplier);
    }

    // One cast or status application owns this registry until its lifetime ends.
    public sealed class CombatHitSequence
    {
        private readonly Combatant source;
        private readonly CombatEffectQueue.EffectLineage? origin;
        private readonly HashSet<(Guid Target, int Index, int Window)> appliedHits = new();
        private bool closed;

        public CombatHitSequence(Combatant source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            origin = source.Effects?.CurrentLineage;
        }

        public Guid Id { get; } = Guid.NewGuid();

        public DamageResult RegisterHit(Combatant? target, CombatHit hit)
        {
            HitOutcome outcome = Validate(target, hit);
            if (outcome != HitOutcome.Applied)
            {
                return new DamageResult(outcome);
            }

            // Reserve before notifying listeners, including those that try to register the same hit.
            appliedHits.Add((target!.Id, hit.HitIndex, hit.HitWindow));
            return source.Effects != null && origin != null
                ? source.Effects.WithLineage(origin, () => target!.ApplyHit(Id, source, hit))
                : target!.ApplyHit(Id, source, hit);
        }

        public void Close()
        {
            closed = true;
            appliedHits.Clear();
        }

        private HitOutcome Validate(Combatant? target, CombatHit hit)
        {
            if (closed || source.IsRetired)
            {
                return HitOutcome.Inactive;
            }
            if (source.IsDead)
            {
                return HitOutcome.DeadSource;
            }
            if (target == null || target.IsRetired)
            {
                return HitOutcome.MissingTarget;
            }
            if (source.Id == target.Id)
            {
                return HitOutcome.SelfHit;
            }
            if (source.Faction == target.Faction || source.Faction == CombatFaction.Neutral ||
                target.Faction == CombatFaction.Neutral)
            {
                return HitOutcome.NonHostile;
            }
            if (!hit.IsValid || !ReferenceEquals(source.Effects, target.Effects))
            {
                return HitOutcome.InvalidHit;
            }
            if (appliedHits.Contains((target.Id, hit.HitIndex, hit.HitWindow)))
            {
                return HitOutcome.Duplicate;
            }
            if (target.IsDead)
            {
                return HitOutcome.DeadTarget;
            }
            if (source.IsPublishing || target.IsPublishing)
            {
                return HitOutcome.Reentrant;
            }
            if (target.Statuses.BlocksIncomingHits)
            {
                return HitOutcome.Protected;
            }
            return HitOutcome.Applied;
        }
    }
}
