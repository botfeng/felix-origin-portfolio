#nullable enable

using System;
using System.Collections.Generic;

namespace Felix.Core.Combat
{
    [Flags]
    public enum CombatStatusFlags { None = 0, BlockAttacks = 1, BlockIncomingHits = 2 }

    public readonly struct PeriodicCombatDamage
    {
        public PeriodicCombatDamage(float interval, DamageType type, float baseDamage)
        {
            Interval = interval;
            Hit = new CombatHit(0, 0, type, baseDamage, canCrit: false);
        }

        public float Interval { get; }
        internal CombatHit Hit { get; }
        internal bool IsValid => CombatNumbers.IsPositive(Interval) && Hit.IsValid;
    }

    public sealed class CombatStatusSpec
    {
        public CombatStatusSpec(string id, float duration, CombatStatusFlags flags,
            PeriodicCombatDamage? periodicDamage = null, float movementScale = 1f, float attackScale = 1f, float damageTakenScale = 1f, bool refreshOnRepeat = false)
        {
            Id = id;
            Duration = duration;
            Flags = flags;
            PeriodicDamage = periodicDamage;
            MovementScale = movementScale;
            AttackScale = attackScale;
            DamageTakenScale = damageTakenScale;
            RefreshOnRepeat = refreshOnRepeat;
        }

        public string Id { get; }
        public float Duration { get; }
        public CombatStatusFlags Flags { get; }
        public PeriodicCombatDamage? PeriodicDamage { get; }
        public float MovementScale { get; }
        public float AttackScale { get; }
        public float DamageTakenScale { get; }
        public bool RefreshOnRepeat { get; }

        internal bool IsValid => !string.IsNullOrWhiteSpace(Id) && CombatNumbers.IsPositive(Duration) && MovementScale is >= 0 and <= 2 && AttackScale is > 0 and <= 2 && DamageTakenScale is > 0 and <= 2 &&
            (Flags & ~(CombatStatusFlags.BlockAttacks | CombatStatusFlags.BlockIncomingHits)) == 0 &&
            (PeriodicDamage is not { } periodic || (periodic.IsValid && periodic.Interval <= Duration &&
                (double)Duration / periodic.Interval < int.MaxValue));
    }

    public sealed class CombatStatuses
    {
        private const double TickRoundingTolerance = 1e-6;

        private readonly Combatant owner;
        private readonly Dictionary<string, ActiveStatus> statuses = new(StringComparer.Ordinal);
        private readonly List<ActiveStatus> updateBuffer = new();
        private bool advancing;

        internal CombatStatuses(Combatant owner) => this.owner = owner;

        public float MovementScale
        {
            get
            {
                float slow = 1f, haste = 1f;
                foreach (var entry in statuses.Values)
                {
                    slow = Math.Min(slow, entry.Spec.MovementScale);
                    haste = Math.Max(haste, entry.Spec.MovementScale);
                }
                return slow * haste;
            }
        }

        public float AttackScale
        {
            get
            {
                float scale = 1f;
                foreach (var entry in statuses.Values) scale *= entry.Spec.AttackScale;
                return Math.Clamp(scale, .35f, 2f);
            }
        }
        public float DamageTakenScale
        {
            get
            {
                float scale = 1f;
                foreach (var entry in statuses.Values) scale *= entry.Spec.DamageTakenScale;
                return Math.Clamp(scale, .35f, 2f);
            }
        }
        public IEnumerable<(string Id, float Remaining)> Active
        {
            get
            {
                foreach (var entry in statuses.Values)
                    yield return (entry.Spec.Id, (float)(entry.Spec.Duration - entry.Elapsed));
            }
        }

        public bool BlocksAttacks => HasFlag(CombatStatusFlags.BlockAttacks);
        public bool BlocksIncomingHits => HasFlag(CombatStatusFlags.BlockIncomingHits);
        public event Action<CombatStatusSpec>? Applied;
        public event Action<CombatStatusSpec>? Removed;

        public bool HasStatus(string id) => statuses.ContainsKey(id);

        public bool TryApply(Combatant? source, CombatStatusSpec? spec)
        {
            if (owner.IsDead || owner.IsRetired || owner.IsPublishing || source == null || source.IsDead ||
                source.IsRetired || source.IsPublishing || spec == null || !spec.IsValid ||
                !ReferenceEquals(source.Effects, owner.Effects))
            {
                return false;
            }

            if (statuses.TryGetValue(spec.Id, out var current))
            {
                if (!spec.RefreshOnRepeat) return false;
                current.Sequence?.Close();
                statuses.Remove(spec.Id);
            }
            statuses.Add(spec.Id, new ActiveStatus(source, spec));
            owner.Publish(() => Applied?.Invoke(spec));
            return true;
        }

        public bool TryRemove(string id)
        {
            if (owner.IsPublishing || !statuses.TryGetValue(id, out ActiveStatus? entry))
            {
                return false;
            }

            statuses.Remove(id);
            entry.Sequence?.Close();
            owner.Publish(() => Removed?.Invoke(entry.Spec));
            return true;
        }

        public void Tick(float delta)
        {
            if (advancing || owner.IsPublishing || owner.IsDead || owner.IsRetired ||
                !CombatNumbers.IsPositive(delta))
            {
                return;
            }

            advancing = true;
            try
            {
                updateBuffer.AddRange(statuses.Values);
                foreach (ActiveStatus entry in updateBuffer)
                {
                    Advance(entry, delta);
                }
            }
            finally
            {
                updateBuffer.Clear();
                advancing = false;
            }
        }

        internal List<CombatStatusSpec>? DetachAll()
        {
            if (statuses.Count == 0)
            {
                return null;
            }

            var removed = new List<CombatStatusSpec>(statuses.Count);
            foreach (ActiveStatus entry in statuses.Values)
            {
                entry.Sequence?.Close();
                removed.Add(entry.Spec);
            }
            statuses.Clear();
            return removed;
        }

        internal void NotifyRemoved(List<CombatStatusSpec>? removed)
        {
            if (removed == null)
            {
                return;
            }
            foreach (CombatStatusSpec spec in removed)
            {
                Removed?.Invoke(spec);
            }
        }

        private void Advance(ActiveStatus entry, float delta)
        {
            if (!IsCurrent(entry))
            {
                return;
            }

            entry.Elapsed = Math.Min(entry.Spec.Duration, entry.Elapsed + delta);
            if (entry.Spec.PeriodicDamage is { } periodic)
            {
                int latestDue = (int)Math.Floor(Math.Min(int.MaxValue - 1d,
                    entry.Elapsed / periodic.Interval + TickRoundingTolerance));
                while (entry.NextTick <= latestDue && IsCurrent(entry))
                {
                    int index = entry.NextTick++;
                    DamageResult result = entry.Sequence!.RegisterHit(owner,
                        new CombatHit(index, 0, periodic.Hit.Type, periodic.Hit.BaseDamage, canCrit: false));
                    if (result.Outcome != HitOutcome.Applied)
                    {
                        // A rejected tick publishes no event. Process future ticks on the original clock.
                        entry.NextTick = latestDue + 1;
                        break;
                    }
                }
            }

            if (entry.Elapsed >= entry.Spec.Duration && IsCurrent(entry))
            {
                TryRemove(entry.Spec.Id);
            }
        }

        private bool IsCurrent(ActiveStatus entry) =>
            statuses.TryGetValue(entry.Spec.Id, out ActiveStatus? current) && ReferenceEquals(entry, current);

        private bool HasFlag(CombatStatusFlags flag)
        {
            foreach (ActiveStatus entry in statuses.Values)
            {
                if ((entry.Spec.Flags & flag) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        private sealed class ActiveStatus
        {
            public ActiveStatus(Combatant source, CombatStatusSpec spec)
            {
                Spec = spec;
                if (spec.PeriodicDamage.HasValue)
                {
                    Sequence = new CombatHitSequence(source);
                }
            }

            public CombatStatusSpec Spec { get; }
            public CombatHitSequence? Sequence { get; }
            public double Elapsed { get; set; }
            public int NextTick { get; set; } = 1;
        }
    }
}
