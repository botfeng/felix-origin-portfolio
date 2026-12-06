#nullable enable

using System;
using System.Collections.Generic;
using Felix.Core.Combat;

namespace Felix.Core.Skills
{
    public enum SkillUseResult { Started, InvalidDefinition, Dead, Cooldown, InsufficientResource, ActionBlocked }

    public readonly struct SkillSpec
    {
        public SkillSpec(string id, float cost, float cooldown)
        {
            Id = id;
            Cost = cost;
            Cooldown = cooldown;
        }

        public string Id { get; }
        public float Cost { get; }
        public float Cooldown { get; }
        public bool IsValid => !string.IsNullOrWhiteSpace(Id) && CombatNumbers.IsNonNegative(Cost) &&
            CombatNumbers.IsNonNegative(Cooldown);
    }

    public readonly struct SkillResourceSpec
    {
        public SkillResourceSpec(float maximum, float regenerationPerSecond, float regenerationDelay)
        {
            Maximum = maximum;
            RegenerationPerSecond = regenerationPerSecond;
            RegenerationDelay = regenerationDelay;
        }

        public float Maximum { get; }
        public float RegenerationPerSecond { get; }
        public float RegenerationDelay { get; }
        public bool IsValid => CombatNumbers.IsPositive(Maximum) &&
            CombatNumbers.IsNonNegative(RegenerationPerSecond) && CombatNumbers.IsNonNegative(RegenerationDelay);
    }

    public sealed class SkillExecution
    {
        private readonly Combatant owner;
        private readonly SkillResourceSpec resource;
        private readonly Dictionary<string, double> readyTimes = new(StringComparer.Ordinal);
        private readonly float? baseAdventureResource;
        private double time;
        private double resourceValue;
        private double regenerationStarts;

        public SkillExecution(Combatant owner, SkillResourceSpec resource,float? baseAdventureResource=null)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            if (!resource.IsValid)
            {
                throw new ArgumentException("Invalid skill resource settings.", nameof(resource));
            }

            this.resource = resource;
            this.baseAdventureResource=baseAdventureResource;
            resourceValue = MaximumResource;
        }

        public float CurrentResource => (float)Math.Min(resourceValue, MaximumResource);
        public float MaximumResource => owner.AdventureStats is { } stats ?
            (baseAdventureResource.HasValue ? Math.Max(1f,resource.Maximum+stats.Technique-baseAdventureResource.Value) : stats.Technique) : resource.Maximum;
        public event Action<SkillSpec>? Started;

        public float RemainingCooldown(string id) =>
            readyTimes.TryGetValue(id, out double ready) ? (float)Math.Max(0d, ready - time) : 0f;

        public SkillUseResult TryUse(SkillSpec skill, Func<bool> tryStartAction)
        {
            if (!skill.IsValid || tryStartAction == null)
            {
                return SkillUseResult.InvalidDefinition;
            }
            if (owner.IsDead || owner.IsRetired)
            {
                return SkillUseResult.Dead;
            }
            if (RemainingCooldown(skill.Id) > 0f)
            {
                return SkillUseResult.Cooldown;
            }
            double available = Math.Min(resourceValue, MaximumResource);
            if (skill.Cost > available)
            {
                return SkillUseResult.InsufficientResource;
            }
            if (!tryStartAction())
            {
                return SkillUseResult.ActionBlocked;
            }

            if (skill.Cost > 0f)
            {
                resourceValue = available - skill.Cost;
                regenerationStarts = time + resource.RegenerationDelay;
            }
            if (skill.Cooldown > 0f)
            {
                readyTimes[skill.Id] = time + skill.Cooldown;
            }
            Started?.Invoke(skill);
            return SkillUseResult.Started;
        }

        public void Tick(float gameDelta)
        {
            if (!CombatNumbers.IsPositive(gameDelta))
            {
                return;
            }
            double previousTime = time;
            time += gameDelta;
            if (!owner.IsDead && !owner.IsRetired && time > regenerationStarts)
            {
                double regenerationTime = time - Math.Max(previousTime, regenerationStarts);
                resourceValue = Math.Min(MaximumResource, resourceValue + regenerationTime * resource.RegenerationPerSecond);
            }
        }
    }
}
