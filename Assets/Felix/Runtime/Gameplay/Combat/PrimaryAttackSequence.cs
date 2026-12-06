#nullable enable

using System;
using Felix.Core.Combat;
using Felix.Core.Skills;
using Felix.Data;
using Felix.Runtime.Characters;
using Felix.Runtime.Skills;
using UnityEngine;

namespace Felix.Runtime.Combat
{
    // Owns input and continuation only. The melee or projectile action owns elapsed time and contacts.
    internal sealed class PrimaryAttackSequence : IDisposable
    {
        private readonly PrimaryAttackCatalog.Chain chain;
        private readonly ThirdPersonPlayerController player;
        private readonly MeleeAttackBehaviour melee;
        private readonly RangedCombat? ranged;
        private readonly MeleeSkillController skills;
        private readonly MeleeAttackDefinition[] meleeSteps;
        private readonly float damageScale;
        private int current = -1, next;
        private bool queued;
        private double earliestAttack, continuesUntil;
        internal static readonly bool TraceEnabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-felixPrimaryTrace") >= 0;

        internal PrimaryAttackSequence(PrimaryAttackCatalog.Chain chain, ThirdPersonPlayerController player,
            MeleeAttackBehaviour melee, RangedCombat? ranged, MeleeSkillController skills)
        {
            this.chain = chain;
            this.player = player;
            this.melee = melee;
            this.ranged = ranged;
            this.skills = skills;
            damageScale = chain.DamageScale(skills.PrimaryCycle);
            meleeSteps = ranged == null ? Array.ConvertAll(chain.steps, step => skills.CreatePrimaryStep(step, damageScale))
                : Array.Empty<MeleeAttackDefinition>();
        }

        private bool Executing => current >= 0 && (ranged != null ? ranged.PrimaryActive : melee.ActiveDefinition == meleeSteps[current]);
        private float Elapsed => ranged?.PrimaryElapsed ?? melee.Elapsed;
        internal string? Action => Executing ? chain.steps[current].action : null;
        internal bool InProgress => current >= 0;
        internal uint ActionSerial { get; private set; }

        internal SkillUseResult? Press()
        {
            if (current >= 0)
            {
                BufferPress();
                return null;
            }
            if (Time.timeAsDouble > continuesUntil) next = 0;
            return Time.timeAsDouble >= earliestAttack ? Start() : null;
        }

        internal void BufferPress()
        {
            if (!Executing) return;
            var step = chain.steps[current];
            if (Elapsed >= step.Link - step.buffer) queued = true;
        }

        internal SkillUseResult? AfterCombatTick(bool mayContinue)
        {
            if (current < 0) return null;
            if (Executing)
            {
                if (!queued || !mayContinue || Elapsed < chain.steps[current].Link) return null;
                StopAction();
            }
            float grace = chain.steps[current].recoveryGrace;
            current = -1;
            player.PrimaryTravelRemaining = null;
            bool consume = queued && mayContinue;
            queued = false;
            if (!mayContinue) { next = 0; return null; }
            continuesUntil = Time.timeAsDouble + grace;
            if (!consume) return null;
            // The underlying timing has completed even after a low-FPS frame or hit stop.
            return Start();
        }

        private SkillUseResult Start()
        {
            var step = chain.steps[next];
            SkillUseResult result = ranged != null
                ? ranged.TryPrimary(skills.Execution, step, damageScale)
                : skills.UsePrimary(meleeSteps[next], player.transform.forward);
            if (result != SkillUseResult.Started) return result;
            current = next;
            ActionSerial++;
            next = (next + 1) % chain.steps.Length;
            earliestAttack = Time.timeAsDouble + step.duration;
            player.PrimaryTravelRemaining = step.travel;
            if (TraceEnabled) Trace("start", step.action, (int)ActionSerial);
            return result;
        }

        internal bool CancelForDodge() => CancelIfAllowed(dodge: true);
        internal bool CancelForSkill() => CancelIfAllowed(dodge: false);
        internal void ResumeMovement()
        {
            if (Executing && !queued && Elapsed >= chain.steps[current].moveFrom) Cancel();
        }

        internal void BowPresentation(out float pull, out float recoil, out bool nocked)
        {
            pull = recoil = 0f;
            nocked = false;
            if (!Executing) return;
            float elapsed = Elapsed;
            float untilNext = float.PositiveInfinity;
            float last = float.NegativeInfinity;
            foreach (var contact in chain.steps[current].hits)
            {
                if (elapsed < contact.time) { untilNext = contact.time - elapsed; break; }
                last = contact.time;
            }
            float age = elapsed - last;
            nocked = !float.IsInfinity(untilNext) && elapsed >= 2f / 60f && age >= 5f / 60f;
            if (nocked) pull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f / 60f, 3f / 60f, untilNext));
            if (age < 9f / 60f) recoil = Mathf.Sin(age * 91.2f) * Mathf.Exp(-age * 25.2f) * .036f;
        }

        private bool CancelIfAllowed(bool dodge)
        {
            if (Executing && Elapsed < (dodge ? chain.steps[current].dodgeFrom : chain.steps[current].skillFrom))
                return false;
            Cancel();
            return true;
        }

        internal void Cancel()
        {
            if (Executing) StopAction();
            current = -1;
            next = 0;
            queued = false;
            continuesUntil = 0;
            player.PrimaryTravelRemaining = null;
        }

        private void StopAction()
        {
            if (ranged != null) ranged.CancelPrimary();
            else melee.Cancel();
        }

        internal static void Trace(string stage, string action, int ordinal) =>
            Debug.Log(FormattableString.Invariant($"PrimaryTrace {stage} {action} {ordinal} {Time.timeAsDouble:F5}"));

        public void Dispose()
        {
            Cancel();
            foreach (var stage in meleeSteps) UnityEngine.Object.Destroy(stage);
        }
    }
}
