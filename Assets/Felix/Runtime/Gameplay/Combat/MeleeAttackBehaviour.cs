#nullable enable

using System;
using Felix.Core.Combat;
using Felix.Core.Movement;
using Felix.Data;
using Felix.Runtime.Characters;
using Felix.Runtime.Presentation;
using UnityEngine;

namespace Felix.Runtime.Combat
{
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CombatantBehaviour))]
    public sealed class MeleeAttackBehaviour : MonoBehaviour
    {
        private readonly Collider[] nearby = new Collider[16];
        private readonly RaycastHit[] obstructions = new RaycastHit[16];
        private CombatantBehaviour owner = null!;
        private ThirdPersonPlayerController? movement;
        private Action resolveHits = null!;
        private Combatant? sequenceOwner;
        private CombatAttack? sequence;
        private MeleeAttackDefinition? definition;
        private Vector3 direction;
        private Transform? blade;
        private int presentedWindow;
        private int stoppedWindow;
        private int startedPrimaryFrame = -1;
        private HitStopController? hitStop;

        public CombatantBehaviour Owner => owner;
        public AttackPhase Phase => sequence?.Phase ?? AttackPhase.Idle;
        internal float Elapsed => sequence?.Elapsed ?? 0f;
        public Vector3 SwingDirection => direction;
        public MeleeAttackDefinition? ActiveDefinition => Phase == AttackPhase.Idle ? null : definition;
        public event Action<DamageResult>? HitLanded;
        internal event Action<MeleeImpact>? FirstImpactInWindow;
        public event Action<MeleeAttackDefinition, int, Vector3>? WindowOpened;

        private CharacterMovementState MovementState => movement != null ? movement.State : CharacterMovementState.Idle;

        internal void SetHitStop(HitStopController? controller) => hitStop = controller;

        private void Awake()
        {
            owner = GetComponent<CombatantBehaviour>();
            movement = GetComponent<ThirdPersonPlayerController>();
            resolveHits = ResolveHits;
            if (movement != null) blade = transform.Find("PoseRoot/RightShoulder/WeaponSocket/Ash Guard Sword/Blade");
        }

        public bool TryAttack(MeleeAttackDefinition attack, Vector3 aim) => TryAttack(attack, aim, false);

        internal bool TryAttack(MeleeAttackDefinition attack, Vector3 aim, bool primary)
        {
            aim.y = 0f;
            float magnitude = aim.sqrMagnitude;
            if (HitStopController.IsMenuPaused || !isActiveAndEnabled || attack == null || !attack.IsValid ||
                !(magnitude > 0.0001f) || float.IsInfinity(magnitude))
            {
                return false;
            }

            Combatant currentOwner = owner.State;
            if (!ReferenceEquals(currentOwner, sequenceOwner))
            {
                sequenceOwner = currentOwner;
                sequence = new CombatAttack(currentOwner);
            }

            if (!sequence!.TryStart(attack.Spec, MovementState))
            {
                return false;
            }

            definition = attack;
            direction = aim / Mathf.Sqrt(magnitude);
            presentedWindow = -1;
            stoppedWindow = -1;
            startedPrimaryFrame = primary ? Time.frameCount : -1;
            return true;
        }

        private void Update()
        {
            if (HitStopController.IsFrozen || sequence == null || startedPrimaryFrame == Time.frameCount) return;
            if (owner.State.Statuses.BlocksAttacks) Cancel();
            else sequence.Tick(Time.deltaTime, MovementState, resolveHits);
        }

        private void OnDisable() => Cancel();

        private Vector3 SwingOrigin(MeleeAttackDefinition attack)
        {
            Vector3 seat = movement is { IsRiding: true } ? movement.ExpeditionSeat : Vector3.zero;
            return transform.position + Vector3.up * (attack.OriginHeight + seat.y) +
                transform.TransformVector(new Vector3(seat.x, 0f, seat.z));
        }

        public bool CanReach(MeleeAttackDefinition attack, CombatantBehaviour target, Vector3 aim)
        {
            aim.y = 0f;
            if (aim.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            Vector3 origin = SwingOrigin(attack);
            Vector3 facing = aim.normalized;
            foreach (Collider collider in target.GetComponentsInChildren<Collider>())
            {
                if (collider.enabled && !collider.isTrigger &&
                    (attack.GeometryMask.value & (1 << collider.gameObject.layer)) != 0 &&
                    CanHitCollider(collider, target, attack, origin, facing, out _))
                {
                    return true;
                }
            }
            return false;
        }

        internal void Cancel()
        {
            sequence?.Cancel();
            definition = null;
        }

        private void ResolveHits()
        {
            MeleeAttackDefinition activeDefinition = definition!;
            Vector3 origin = SwingOrigin(activeDefinition);
            int mask = activeDefinition.GeometryMask.value;
            float reach = activeDefinition.Reach;
            int count = Physics.OverlapSphereNonAlloc(origin, reach, nearby, mask, QueryTriggerInteraction.Collide);
            Collider[] candidates = nearby;
            if (count == nearby.Length)
            {
                candidates = Physics.OverlapSphere(origin, reach, mask, QueryTriggerInteraction.Collide);
                count = candidates.Length;
            }

            Guid activeId = sequence!.InstanceId;
            int activeWindow = sequence.ActiveWindowIndex;
            if (presentedWindow != activeWindow)
            {
                presentedWindow = activeWindow;
                if (startedPrimaryFrame >= 0 && PrimaryAttackSequence.TraceEnabled)
                    PrimaryAttackSequence.Trace("contact", activeDefinition.name, activeWindow);
                bool heavy = activeDefinition.ImpactStrength >= .65f;
                FelixAudio.Instance?.Play(heavy ? AudioCue.HeavySwing : AudioCue.Swing, origin,
                    heavy ? .81f : .55f, activeId, .10f);
                WindowOpened?.Invoke(activeDefinition, activeWindow, direction);
            }
            for (int i = 0; i < count && sequence.InstanceId == activeId; i++)
            {
                Collider collider = candidates[i];
                if (collider == null)
                {
                    continue;
                }

                CombatantBehaviour target = collider.GetComponentInParent<CombatantBehaviour>();
                if (target == null || !target.isActiveAndEnabled || target == owner)
                {
                    continue;
                }

                if (collider.isTrigger && (!collider.TryGetComponent<WeakPointVolume>(out var weak) || blade == null ||
                    !blade.gameObject.activeInHierarchy || !weak.ContactsBlade(blade,out _))) continue;
                if (!CanHitCollider(collider, target, activeDefinition, origin, direction, out Vector3 surface))
                {
                    continue;
                }

                float multiplier = target.DirectMultiplier(surface, collider);
                if (blade != null && blade.gameObject.activeInHierarchy)
                {
                    foreach (var zone in target.WeakPoints)
                        if (zone.isActiveAndEnabled && zone.Multiplier > multiplier && zone.ContactsBlade(blade, out Vector3 point) &&
                            WithinArc(activeDefinition, origin, direction, point) &&
                            !IsObstructed(origin, point-origin, target, mask))
                        {
                            multiplier = zone.Multiplier;
                            surface = point;
                        }
                }
                DamageResult result = sequence.RegisterHit(target.State,multiplier);
                if (result.Outcome == HitOutcome.Applied)
                {
                    if (result.AppliedDamage > 0f)
                    {
                        Vector3 outward = Vector3.ProjectOnPlane(surface - origin, Vector3.up);
                        var impact = new MeleeImpact(result, surface,
                            outward.sqrMagnitude > .0001f ? outward.normalized : direction, activeDefinition.ImpactStrength);
                        GrowthCombatEffects.Apply(activeDefinition.CultivatedArt, owner.State, target);
                        target.PresentImpact(impact);
                        if (stoppedWindow != activeWindow)
                        {
                            stoppedWindow = activeWindow;
                            FirstImpactInWindow?.Invoke(impact);
                            // A lethal hit on the player releases the battle's time lease.
                            if (!(result.WasFatal && target.State.Faction == CombatFaction.Player))
                                hitStop?.Request(result, activeDefinition.HitStopMilliseconds);
                        }
                    }
                    HitLanded?.Invoke(result);
                }
            }
        }

        private bool CanHitCollider(Collider collider, CombatantBehaviour target, MeleeAttackDefinition attack,
            Vector3 origin, Vector3 aim, out Vector3 surface)
        {
            // Collider.ClosestPoint accepts convex shapes. Bounds give a conservative fallback for other shapes.
            surface = collider is BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true }
                ? collider.ClosestPoint(origin)
                : collider.bounds.center;
            return WithinArc(attack, origin, aim, surface) && !IsObstructed(origin, surface-origin, target, attack.GeometryMask.value);
        }

        private static bool WithinArc(MeleeAttackDefinition attack, Vector3 origin, Vector3 aim, Vector3 surface)
        {
            Vector3 offset = surface - origin;
            Vector3 flatOffset = new(offset.x, 0f, offset.z);
            float minimumDot = Mathf.Cos(attack.ArcDegrees * 0.5f * Mathf.Deg2Rad);
            return offset.sqrMagnitude <= attack.Reach * attack.Reach &&
                (flatOffset.sqrMagnitude <= 0.0001f || Vector3.Dot(aim, flatOffset.normalized) >= minimumDot);
        }

        private bool IsObstructed(Vector3 origin, Vector3 offset, CombatantBehaviour target, int mask)
        {
            float distance = offset.magnitude;
            if (distance <= 0.001f)
            {
                return false;
            }

            Vector3 ray = offset / distance;
            int count = Physics.RaycastNonAlloc(origin, ray, obstructions, distance, mask, QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = obstructions;
            if (count == obstructions.Length)
            {
                hits = Physics.RaycastAll(origin, ray, distance, mask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            for (int i = 0; i < count; i++)
            {
                Collider collider = hits[i].collider;
                if (collider != null && !collider.transform.IsChildOf(owner.transform) &&
                    !collider.transform.IsChildOf(target.transform))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
