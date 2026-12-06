#nullable enable

using System;
using Felix.Core.Adventure;

namespace Felix.Core.Combat
{
    public enum CombatFaction
    {
        Neutral,
        Player,
        Hostile
    }

    public sealed class Combatant
    {
        private bool notifying;
        private readonly float[] resistance = new float[7];

        public Combatant(Guid id, CombatFaction faction, float maximumHealth, CombatEffectQueue? effects = null)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("A combatant needs a non-empty identity.", nameof(id));
            }

            if (!Enum.IsDefined(typeof(CombatFaction), faction))
            {
                throw new ArgumentOutOfRangeException(nameof(faction));
            }

            if (!CombatNumbers.IsPositive(maximumHealth))
            {
                throw new ArgumentOutOfRangeException(nameof(maximumHealth));
            }

            Id = id;
            Faction = faction;
            MaximumHealth = maximumHealth;
            CurrentHealth = maximumHealth;
            Effects = effects;
            Statuses = new CombatStatuses(this);
        }

        public Guid Id { get; }
        public CombatFaction Faction { get; }
        public float MaximumHealth { get; private set; }
        public TrialStats? AdventureStats { get; private set; }
        public float CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth == 0f;
        public bool IsRetired { get; private set; }
        public CombatStatuses Statuses { get; }
        public CombatEffectQueue? Effects { get; }
        internal bool IsPublishing => notifying || Effects?.IsPublishing == true;

        public event Action<DamageResult>? Hit;
        public event Action<DamageResult>? Died;

        public void ConfigureAdventureStats(TrialStats stats, bool levelUp = false)
        {
            if (stats.Health <= 0 || stats.Attack <= 0 || stats.Defense < 0 || stats.Technique <= 0)
                throw new ArgumentException("Invalid combat attributes.", nameof(stats));

            float bonus = levelUp ? Math.Max(0f, stats.Health - MaximumHealth) : 0f;
            MaximumHealth = stats.Health;
            if (!IsDead) CurrentHealth = Math.Min(MaximumHealth, CurrentHealth + bonus);
            AdventureStats = stats;
        }

        public void Heal(float amount)
        {
            if (!IsDead && !IsRetired && CombatNumbers.IsPositive(amount)) CurrentHealth=Math.Min(MaximumHealth,CurrentHealth+amount);
        }

        public void SetResistance(DamageType type,float amount)
        {
            if (!Enum.IsDefined(typeof(DamageType),type) || float.IsNaN(amount) || amount < -.75f || amount > .75f)
                throw new ArgumentOutOfRangeException(nameof(amount));
            resistance[(int)type]=amount;
        }

        public void ClearStatuses() => Statuses.DetachAll();

        public void Retire()
        {
            IsRetired = true;
            ClearStatuses();
        }

        internal DamageResult ApplyHit(Guid attackId, Combatant source, CombatHit hit)
        {
            float before = CurrentHealth;
            int chance = Math.Min(5000, source.AdventureStats?.Critical ?? 0);
            uint roll = unchecked((uint)(attackId.GetHashCode() ^ Id.GetHashCode() ^ hit.HitWindow * 7919 ^ hit.HitIndex * 104729));
            bool critical = hit.CanCrit && chance > 0 && roll % 10000u < chance;
            double damage = ResolveDamage(source, hit) * (double)source.Statuses.AttackScale * Statuses.DamageTakenScale *
                (1d - resistance[(int)hit.Type]) * hit.WeakPointMultiplier * (critical ? 1.5d : 1d);
            CurrentHealth = (float)Math.Max(0d, before - damage);
            var result = new DamageResult(attackId, source.Id, Id, hit, before, CurrentHealth, Effects?.CurrentDepth ?? 0, critical);
            var removedStatuses = result.WasFatal ? Statuses.DetachAll() : null;
            Publish(() =>
            {
                Hit?.Invoke(result);
                if (result.WasFatal)
                {
                    Died?.Invoke(result);
                    Statuses.NotifyRemoved(removedStatuses);
                }
            });
            return result;
        }

        private float ResolveDamage(Combatant source, CombatHit hit)
        {
            if (AdventureStats == null && source.AdventureStats == null) return hit.BaseDamage;

            const double referenceAttack = 20;
            bool scalesWithAttack = hit.UseAdventureScaling || hit.CanCrit && hit.Type is DamageType.Slash or DamageType.Pierce;
            double attack = scalesWithAttack ? source.AdventureStats?.Attack ?? referenceAttack : referenceAttack;
            double defense = AdventureStats?.Defense ?? 0;
            double damage = hit.BaseDamage * (attack / referenceAttack) * (100.0 / (100.0 + defense));
            return (float)Math.Min(float.MaxValue, Math.Max(1, Math.Round(damage, MidpointRounding.AwayFromZero)));
        }

        internal void Publish(Action notify)
        {
            if (Effects == null)
            {
                Notify();
            }
            else
            {
                Effects.Publish(Notify);
            }

            void Notify()
            {
                notifying = true;
                try
                {
                    notify();
                }
                finally
                {
                    notifying = false;
                }
            }
        }
    }
}
