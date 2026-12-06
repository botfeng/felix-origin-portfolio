#nullable enable

using System;
using Felix.Core.Combat;
using Felix.Core.Adventure;
using Felix.Data;
using Felix.Runtime.Presentation;
using UnityEngine;

namespace Felix.Runtime.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatantBehaviour : MonoBehaviour
    {
        [SerializeField] private CombatantProfile? profile;
        [SerializeField] private CombatFaction faction;
        // Unity remaps these references when a live actor is cloned, just like its bone hierarchy.
        [SerializeField, HideInInspector] private Collider? navigationBody, damageBody;
        [SerializeField, HideInInspector] private WeakPointVolume[] weakPoints = Array.Empty<WeakPointVolume>();
        private Combatant? state;
        private CombatEffectQueue? effects;

        public Combatant State => state ??= CreateCombatant();
        internal event Action<MeleeImpact>? ImpactReceived;

        internal void BindWeakPoints(System.Collections.Generic.IReadOnlyList<MeleeEnemyDefinition.WeakPoint> definitions, Collider navigation, Vector2 torso)
        {
            if (weakPoints.Length != 0 || definitions == null || definitions.Count == 0) return;
            if (torso.x > 0f && torso.y >= 2f * torso.x)
            {
                // Keep the wide locomotion capsule for navigation. Direct shots query anatomical
                // volumes so that the capsule cannot intercept an arrow in front of the face.
                navigationBody = navigation;
                var child = new GameObject("Body hit volume");
                child.layer = gameObject.layer;
                child.transform.SetParent(transform,false);
                var capsule = child.AddComponent<CapsuleCollider>();
                capsule.isTrigger = true;
                capsule.radius = torso.x;
                capsule.height = torso.y;
                capsule.center = Vector3.up * (torso.y * .5f);
                damageBody = capsule;
            }
            var zones = new System.Collections.Generic.List<WeakPointVolume>();
            foreach (var item in definitions)
            {
                var bone = string.IsNullOrWhiteSpace(item.bonePath) ? null : transform.Find(item.bonePath);
                if (bone == null || !(item.radius > 0f) || !(item.multiplier >= 1f) ||
                    float.IsInfinity(item.multiplier) || float.IsInfinity(item.radius))
                    throw new InvalidOperationException("Invalid weak point on " + name + ": " + item.bonePath);
                var zone = new GameObject("Weak point " + bone.name);
                zone.layer = gameObject.layer;
                zone.transform.SetParent(bone, false);
                zone.transform.localPosition = item.localCenter;
                var volume = zone.AddComponent<WeakPointVolume>();
                volume.Configure(item.radius,item.multiplier);
                zones.Add(volume);
            }
            weakPoints = zones.ToArray();
        }

        internal bool IsShotSurface(Collider collider)
        {
            if (collider == navigationBody) return false;
            if (!collider.isTrigger) return true;
            if (State.IsDead || State.IsRetired) return false;
            return collider == damageBody || collider.TryGetComponent<WeakPointVolume>(out _);
        }

        internal float DirectMultiplier(Vector3 point, Collider collider)
        {
            float multiplier = 1f;
            foreach (var zone in weakPoints)
                if (zone.isActiveAndEnabled && (zone.Shape == collider || (zone.Shape.ClosestPoint(point)-point).sqrMagnitude < .000001f))
                    multiplier = Mathf.Max(multiplier, zone.Multiplier);
            return multiplier;
        }
        internal System.Collections.Generic.IReadOnlyList<WeakPointVolume> WeakPoints => weakPoints;
        internal Collider? AutomaticAimBody => damageBody ? damageBody : GetComponent<Collider>();

        internal void PresentImpact(MeleeImpact impact)
        {
            ImpactReceived?.Invoke(impact);
            var damage = impact.Damage;
            if (damage.Outcome != HitOutcome.Applied || damage.AppliedDamage <= 0f) return;
            CombatVfx.For(this).Impact(this, impact);
            bool playerHit = faction == CombatFaction.Player;
            var cue = playerHit ? AudioCue.Struck : damage.Type switch
            {
                DamageType.Slash => impact.Strength >= .65f ? AudioCue.SharpHit : AudioCue.SwordHit,
                DamageType.Pierce => AudioCue.ArrowHit,
                DamageType.Fire or DamageType.Frost or DamageType.Lightning => FelixAudio.ElementCue(damage.Type),
                _ => AudioCue.GuardHit
            };
            FelixAudio.Instance?.Play(cue, impact.Point, playerHit ? .86f : Mathf.Lerp(.48f, .82f, impact.Strength),
                damage.SourceId, .10f);
        }

        public void Initialize(CombatantProfile definition, CombatFaction side, CombatEffectQueue? effectQueue = null)
        {
            if (state != null || profile != null)
            {
                throw new InvalidOperationException("This combatant is already configured.");
            }

            profile = definition != null ? definition : throw new ArgumentNullException(nameof(definition));
            faction = side;
            effects = effectQueue;
        }

        private void Update()
        {
            if (!HitStopController.IsMenuPaused) state?.Statuses.Tick(Time.deltaTime);
        }

        private void OnDisable() => state?.ClearStatuses();

        private void OnDestroy() => state?.Retire();

        internal void SetExpeditionLife(TrialStats stats)
        {
            state?.Retire();
            state = new Combatant(Guid.NewGuid(), CombatFaction.Player, stats.Health);
            state.ConfigureAdventureStats(stats, true);
        }

        internal void ResetForValidation(TrialStats? stats = null)
        {
            state?.Retire();
            state = CreateCombatant(stats);
        }

        private Combatant CreateCombatant(TrialStats? stats = null)
        {
            if (profile == null)
            {
                throw new InvalidOperationException($"{name} has no combatant profile.");
            }

            var combatant = new Combatant(Guid.NewGuid(), faction, stats?.Health ?? profile.MaximumHealth, effects);
            if (stats.HasValue) combatant.ConfigureAdventureStats(stats.Value);
            return combatant;
        }
    }
}
