#nullable enable

using System;
using Felix.Core.Movement;

namespace Felix.Core.Combat
{
    public enum DamageType { Slash, Pierce, Fire, Frost, Lightning, Shadow, Arcane }
    public enum AttackPhase { Idle, Windup, Active, Recovery }
    public enum HitOutcome
    {
        Inactive, Applied, MissingTarget, DeadSource, DeadTarget, SelfHit, NonHostile, Duplicate,
        InvalidHit, Reentrant, Protected
    }

    public readonly struct DamageResult
    {
        internal DamageResult(HitOutcome outcome)
        {
            this = default;
            Outcome = outcome;
        }

        internal DamageResult(Guid attackId, Guid sourceId, Guid targetId, CombatHit hit, float before, float after,
            int chainDepth, bool critical = false)
        {
            Outcome = HitOutcome.Applied;
            AttackInstanceId = attackId;
            SourceId = sourceId;
            TargetId = targetId;
            Type = hit.Type;
            HitIndex = hit.HitIndex;
            HitWindow = hit.HitWindow;
            ChainDepth = chainDepth;
            IsCritical = critical;
            WeakPointMultiplier = hit.WeakPointMultiplier;
            Before = before;
            After = after;
        }

        public HitOutcome Outcome { get; }
        public Guid AttackInstanceId { get; }
        public Guid SourceId { get; }
        public Guid TargetId { get; }
        public DamageType Type { get; }
        public int HitIndex { get; }
        public int HitWindow { get; }
        public int ChainDepth { get; }
        public bool IsCritical { get; }
        public float WeakPointMultiplier { get; }
        public float Before { get; }
        public float After { get; }
        public float AppliedDamage => Before - After;
        public bool WasFatal => Outcome == HitOutcome.Applied && After == 0f;
    }

    public readonly struct AttackWindow
    {
        public AttackWindow(float start, float duration)
        {
            Start = start;
            Duration = duration;
        }

        public float Start { get; }
        public float Duration { get; }
        internal double End => (double)Start + Duration;
        internal bool IsValid => CombatNumbers.IsNonNegative(Start) && CombatNumbers.IsPositive(Duration);
    }

    public readonly struct AttackSpec
    {
        private readonly AttackWindow[]? windows;

        public AttackSpec(DamageType type, float baseDamage, float windup, float active, float recovery)
        {
            Type = type;
            BaseDamage = baseDamage;
            Windup = windup;
            Active = active;
            Recovery = recovery;
            windows = null;
        }

        public AttackSpec(DamageType type, float baseDamage, float recovery, AttackWindow[] windows)
            : this(type, baseDamage, 0f, 0f, recovery)
        {
            this.windows = (AttackWindow[])windows.Clone();
            if (this.windows.Length > 0)
            {
                Windup = this.windows[0].Start;
                Active = this.windows[0].Duration;
            }
        }

        public DamageType Type { get; }
        public float BaseDamage { get; }
        public float Windup { get; }
        public float Active { get; }
        public float Recovery { get; }
        internal int WindowCount => windows?.Length ?? 1;
        internal AttackWindow GetWindow(int index) => windows == null ? new AttackWindow(Windup, Active) : windows[index];
        internal double ActiveEnd => GetWindow(WindowCount - 1).End;
        internal double Total => ActiveEnd + Recovery;

        public bool IsValid
        {
            get
            {
                if (!Enum.IsDefined(typeof(DamageType), Type) || !CombatNumbers.IsPositive(BaseDamage) ||
                    !CombatNumbers.IsNonNegative(Recovery) || WindowCount == 0)
                {
                    return false;
                }

                double previousEnd = 0d;
                for (int index = 0; index < WindowCount; index++)
                {
                    AttackWindow window = GetWindow(index);
                    if (!window.IsValid || window.Start < previousEnd)
                    {
                        return false;
                    }
                    previousEnd = window.End;
                }
                return true;
            }
        }
    }

    internal static class CombatNumbers
    {
        public static bool IsPositive(float value) => IsNonNegative(value) && value > 0f;
        public static bool IsNonNegative(float value) => value >= 0f && !float.IsInfinity(value);
    }

    public sealed class CombatAttack
    {
        private readonly Combatant source;
        private CombatHitSequence? hits;
        private AttackSpec spec;
        private double elapsed;
        private int windowIndex;

        public CombatAttack(Combatant source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public Guid InstanceId => hits?.Id ?? Guid.Empty;
        public AttackPhase Phase { get; private set; }
        public float Elapsed => (float)elapsed;
        public int ActiveWindowIndex => windowIndex;

        public static bool AllowsAttack(CharacterMovementState movement)
        {
            return movement is CharacterMovementState.Idle or CharacterMovementState.Move;
        }

        public bool TryStart(AttackSpec definition, CharacterMovementState movement)
        {
            if (Phase != AttackPhase.Idle || source.IsPublishing || !CanAct(movement) || !definition.IsValid)
            {
                return false;
            }

            spec = definition;
            hits = new CombatHitSequence(source);
            elapsed = 0d;
            windowIndex = 0;
            Phase = definition.Windup > 0f ? AttackPhase.Windup : AttackPhase.Active;
            return true;
        }

        public void Tick(float delta, CharacterMovementState movement, Action queryActiveWindow)
        {
            if (Phase == AttackPhase.Idle)
            {
                return;
            }

            if (!CanAct(movement))
            {
                Cancel();
                return;
            }

            if (!CombatNumbers.IsPositive(delta))
            {
                return;
            }

            double next = elapsed + delta;
            Guid current = InstanceId;
            for (int index = windowIndex; index < spec.WindowCount; index++)
            {
                AttackWindow window = spec.GetWindow(index);
                if (window.Start > next)
                {
                    break;
                }
                if (elapsed >= window.End)
                {
                    continue;
                }

                // Sample every window crossed by this frame, even if none remain open at its end.
                windowIndex = index;
                Phase = AttackPhase.Active;
                queryActiveWindow();
                if (InstanceId != current)
                {
                    return;
                }
                if (!CanAct(movement))
                {
                    Cancel();
                    return;
                }
            }

            elapsed = next;
            if (elapsed >= spec.Total)
            {
                Cancel();
            }
            else if (elapsed >= spec.ActiveEnd)
            {
                Phase = AttackPhase.Recovery;
            }
            else if (elapsed >= spec.GetWindow(windowIndex).End)
            {
                Phase = AttackPhase.Windup;
            }
        }

        public DamageResult RegisterHit(Combatant? target, float weakPointMultiplier = 1f) =>
            RegisterHit(target, new CombatHit(windowIndex, windowIndex, spec.Type, spec.BaseDamage, weakPointMultiplier: weakPointMultiplier));

        public DamageResult RegisterHit(Combatant? target, CombatHit hit)
        {
            if (source.IsDead)
            {
                return new DamageResult(HitOutcome.DeadSource);
            }
            if (Phase != AttackPhase.Active || source.IsRetired || source.Statuses.BlocksAttacks)
            {
                return new DamageResult(HitOutcome.Inactive);
            }
            return hits!.RegisterHit(target, hit);
        }

        public void Cancel()
        {
            Phase = AttackPhase.Idle;
            hits?.Close();
            hits = null;
        }

        private bool CanAct(CharacterMovementState movement) =>
            !source.IsDead && !source.IsRetired && !source.Statuses.BlocksAttacks && AllowsAttack(movement);
    }
}
