#nullable enable

using System;
using System.Collections.Generic;
using Felix.Core.Adventure;
using Felix.Core.Combat;
using Felix.Core.Movement;
using Felix.Data;
using Felix.Runtime.AI;
using Felix.Runtime.Characters;
using Felix.Runtime.Combat;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Felix.Runtime.Presentation
{
    [DefaultExecutionOrder(35)]
    public sealed class TrialActorVisual : MonoBehaviour
    {
        [SerializeField] private Transform poseRoot = null!;
        [SerializeField] private Transform rightArm = null!;
        [SerializeField] private Transform leftArm = null!;
        [SerializeField] private Transform rightLeg = null!;
        [SerializeField] private Transform leftLeg = null!;
        [SerializeField] private Transform weaponSocket = null!;
        [SerializeField] private TrailRenderer bladeTrail = null!;
        [SerializeField] private Material arcMaterial = null!;
        [SerializeField] private MeleeAttackDefinition? sweep;
        [SerializeField] private MeleeAttackDefinition? heavy;
        [SerializeField] private MeleeAttackDefinition? triple;

        private readonly List<Number> numbers = new();
        private MaterialPropertyBlock properties = null!;
        private Renderer[] renderers = Array.Empty<Renderer>();
        private ThirdPersonPlayerController? player;
        private MeleeEnemy? enemy;
        private CombatantBehaviour? owner;
        private Combatant? life;
        private MeleeAttackBehaviour? attack;
        private AttackPhase previousPhase;
        private Vector3 oldPosition;
        private float motionClock;
        private float phaseClock;
        private float windupDuration;
        private float poseClock;
        private float hitUntil;
        private bool presentationTint;
        private int emissionColor;
        private int baseColor;
        private int swingWindow = -1;
        private bool contactShown;
        private MeleeAttackDefinition? contactDefinition;
        private Transform head = null!;
        internal ReviewedActor? Reviewed { get; private set; }
        private ArcherMotionFrame reviewedFrame;
        internal PrimaryAttackSequence? PrimarySequence { get; set; }
        private Vector3 reviewedAim;
        internal void AimReviewed(ArcherMotionFrame frame, Vector3 aim) { reviewedFrame = frame; reviewedAim = aim; }
        internal void HideLegacyEquipment()
        {
            if (Reviewed == null) return;
            foreach (var part in poseRoot.GetComponentsInChildren<Renderer>(true)) part.forceRenderingOff = true;
        }
        private AdventureHeroVisual? hero;
        internal Vector3 HeroModelPosition => Reviewed != null ? Reviewed.Model.position : hero != null ? hero.transform.position : transform.position;
        private FieldEnemyVisual? fieldEnemy;
        private Felix.Runtime.Adventure.FieldFighter? fieldFighter;
        internal FieldEnemyVisual? MarchModel => fieldEnemy;
        private Transform? leftGrip, rightGrip;
        private Vector3 leftRest, rightRest, swordRest;
        private Vector2 heroGaze;
        private Vector3 visualVelocity;
        private float heroRaise;
        private bool heroWeaponsHidden;
        private CombatVfx? battleEffects;
        private Transform? importedBladeTip;
        private Vector3 authoredTrailPosition;

        internal bool UseAdultHero(HeroIdentity identity = HeroIdentity.Legacy, string classId = TrialCharacter.Swordsman)
        {
            if (Reviewed != null || hero != null) return true;
            Reviewed = ReviewedActor.SpawnHero(transform, identity, classId);
            if (Reviewed != null) { HideLegacyEquipment(); return true; }
            hero = AdventureHeroVisual.Spawn(transform, gameObject.layer);
            if (hero == null) return false;
            HideTrialClothing(poseRoot);
            leftGrip = leftArm.Find("Gauntlet");
            rightGrip = rightArm.Find("Gauntlet");
            leftRest = leftGrip.localPosition;
            rightRest = rightGrip.localPosition;
            swordRest = weaponSocket.localPosition;
            return true;
        }

        internal static void HideTrialClothing(Transform pose)
        {
            Transform swordSocket = pose.Find("RightShoulder/WeaponSocket");
            foreach (var surface in pose.GetComponentsInChildren<MeshRenderer>(true))
                if (!surface.transform.IsChildOf(swordSocket))
                    surface.forceRenderingOff = true;
        }

        private string goblinStrike = "MobStrike";
        internal void UseFieldEnemy(string id)
        {
            if (fieldEnemy != null || Reviewed != null) return;
            if (id is "Goblin" or "Assassin" or "Warrior")
            {
                Reviewed = ReviewedActor.Spawn(transform, id);
                if (Reviewed != null)
                {
                    goblinStrike = id == "Assassin" ? "KnifeStrike" : id == "Warrior" ? "WarCleave" : "MobStrike";
                    HideLegacyEquipment();
                    return;
                }
            }
            fieldEnemy = FieldEnemyVisual.Spawn(transform, id);
            if (fieldEnemy == null) return;
            fieldFighter = GetComponent<Felix.Runtime.Adventure.FieldFighter>();
            foreach (Renderer renderer in renderers) renderer.forceRenderingOff = true;
        }

        internal bool FitHeroArcher(Transform bow, ArcherMotionFrame frame, float raise, float pitch)
        {
            if (hero == null) return false;
            heroRaise = raise;
            if (Pose is "Jump" or "Airborne" or "Land" or "Hit" or "Dodge")
                hero.CarryBow(bow,leftGrip!,rightGrip!);
            else
                hero.FitArcher(bow,leftGrip!,rightGrip!,frame,visualVelocity,pitch,Time.deltaTime);
            return true;
        }

        internal void FitHeroRanged(Transform weapon, string id, float draw, float raise, float recoil)
        {
            if (hero == null) return;
            heroRaise = raise;
            hero.FitRanged(weapon, leftGrip!, rightGrip!, id == Felix.Core.Adventure.TrialCharacter.Archer,
                draw, raise, recoil);
        }
        private Quaternion restHead;
        private Vector3 recoilDirection;
        private float recoilStrength;
        private float impactAt = float.NegativeInfinity;
        private const float ImpactRecovery = .22f;

        public string Pose { get; private set; } = "Idle";
        public int EmittedWindows { get; private set; }
        public float LastDamageShown { get; private set; }
        public int LiveEffects => (battleEffects?.CountRibbons(this) ?? 0) + numbers.Count;
        public int ImpactCount { get; private set; }
        public Vector3 LastImpactPoint { get; private set; }
        public bool HasImpactReaction => Time.time - impactAt < ImpactRecovery;

        private void Awake()
        {
            player = GetComponent<ThirdPersonPlayerController>();
            enemy = GetComponent<MeleeEnemy>();
            properties = new MaterialPropertyBlock();
            head = poseRoot.Find("Head");
            restHead = head.localRotation;
            authoredTrailPosition = bladeTrail.transform.localPosition;
            emissionColor = Shader.PropertyToID("_EmissionColor");
            baseColor = Shader.PropertyToID("_BaseColor");
            renderers = poseRoot.GetComponentsInChildren<MeshRenderer>();
            oldPosition = transform.position;
        }

        private void OnEnable()
        {
            if (player != null)
            {
                player.PositionReset += ResetPose;
            }
        }

        private void OnDisable()
        {
            if (player != null)
            {
                player.PositionReset -= ResetPose;
            }
            if (attack != null)
            {
                attack.WindowOpened -= OnWindow;
                attack.HitLanded -= OnContact;
            }
            if (life != null)
            {
                life.Hit -= OnHit;
            }
            if (owner != null) owner.ImpactReceived -= OnImpact;
            owner = null;
            attack = null;
            life = null;
            ResetPose();
        }

        private void OnDestroy()
        {
        }

        private void Bind()
        {
            if (owner == null)
            {
                owner = GetComponent<CombatantBehaviour>();
                if (owner != null) owner.ImpactReceived += OnImpact;
            }
            Combatant? current = owner != null ? owner.State : null;
            if (!ReferenceEquals(life, current))
            {
                if (life != null) life.Hit -= OnHit;
                life = current;
                if (life != null) life.Hit += OnHit;
                ResetPose();
            }
            if (attack == null)
            {
                attack = GetComponent<MeleeAttackBehaviour>();
                if (attack != null)
                {
                    attack.WindowOpened += OnWindow;
                    attack.HitLanded += OnContact;
                }
            }
        }

        internal event System.Action? PoseApplied;
        private void LateUpdate()
        {
            Bind();
            if (HitStopController.IsFrozen || Time.deltaTime <= 0f) return;
            UpdateEffects();
            float delta = Time.deltaTime;
            Vector3 displacement = transform.position - oldPosition;
            oldPosition = transform.position;
            visualVelocity = Vector3.ProjectOnPlane(displacement,Vector3.up) / Mathf.Max(delta,.001f);
            float speed = player != null ? player.ActualHorizontalSpeed :
                Vector3.ProjectOnPlane(displacement, Vector3.up).magnitude / Mathf.Max(delta, 0.001f);
            bool inAir = player != null && player.State == CharacterMovementState.Airborne;
            MeleeAttackDefinition? contact = contactDefinition;
            contactDefinition = null;
            AttackPhase phase = contact != null ? AttackPhase.Active : attack != null ? attack.Phase : AttackPhase.Idle;
            if (phase != previousPhase)
            {
                phaseClock = 0f;
                previousPhase = phase;
                if (phase == AttackPhase.Windup)
                {
                    windupDuration = attack?.ActiveDefinition?.Spec.Windup ?? 0.15f;
                    if (enemy == null && attack?.ActiveDefinition is { } opening)
                        (battleEffects ??= CombatVfx.For(this)).Warmup(this, weaponSocket.position,
                            CombatVfxProfiles.Melee(PresentationKey(opening), 0));
                }
            }
            phaseClock += delta;
            if (phase == AttackPhase.Idle) swingWindow = -1;
            if (contact != null) phaseClock = .038f;

            bool land = player is { LandingSpeed: > 0f, IsRiding: false };
            float landRecovery = Reviewed is { UsesArt033Motion: true }
                ? (speed > 2f ? .16f : .24f)
                : (speed > 2f ? .085f : .14f);
            string pose = life?.IsDead == true ? "Death" :
                player != null && player.IsDodging ? "Dodge" :
                inAir ? (player!.AirPhase is PlayerAirPhase.Takeoff or PlayerAirPhase.Rising ? "Jump" : "Airborne") :
                phase != AttackPhase.Idle ? StyleName(contact ?? attack!.ActiveDefinition) :
                Time.time < hitUntil ? "Hit" :
                player is { IsRiding: true } ? "Riding" :
                land || Pose == "Land" && poseClock < landRecovery ? "Land" :
                speed > 0.22f ? "Run" : "Idle";
            if (Pose != pose)
            {
                Pose = pose;
                poseClock = 0f;
            }
            poseClock += delta;
            motionClock += delta * (1.3f + Mathf.Min(speed, 8f) * 2.15f);
            if (hero != null)
            {
                leftGrip!.localPosition = leftRest;
                rightGrip!.localPosition = rightRest;
                weaponSocket.localPosition = swordRest;
            }
            ApplyPose(speed, phase);
            if (Reviewed != null)
            {
                if (enemy == null) Reviewed.AnimateHero(Pose, speed, player is { IsRiding: true }, reviewedFrame, reviewedAim, player, PrimarySequence);
                else Reviewed.Play(Pose == "Death" ? "Death" : Pose == "Hit" ? "Hit" :
                    phase != AttackPhase.Idle ? goblinStrike : speed > .6f ? "Run" : "GuardIdle");
            }
            if (fieldEnemy != null && enemy != null)
                fieldEnemy.Advance(delta, speed, enemy.State == EnemyState.Chase, phase,
                    (contact ?? attack?.ActiveDefinition)?.Spec, phaseClock, contact != null,
                    Pose, poseClock, HasImpactReaction, poseRoot,
                    (contact ?? attack?.ActiveDefinition)?.name is "BeaconSlam" or "FieldCleave", fieldFighter?.CastVisualTime ?? -1f);
            if (hero != null)
            {
                Vector2 deltaPointer = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
                heroGaze = Vector2.Lerp(heroGaze, Vector2.ClampMagnitude(deltaPointer * .018f, 1f),
                    1f - Mathf.Exp(-10f * delta));
                bool dead = Pose == "Death";
                if (dead != heroWeaponsHidden)
                {
                    heroWeaponsHidden = dead;
                    SetWeaponRenderers(weaponSocket, !dead);
                    SetWeaponRenderers(leftArm.Find("Runic codex"), !dead);
                    SetWeaponRenderers(leftArm.Find("Ash longbow"), !dead);
                }
                if (dead || Pose is "Dodge" or "Jump" or "Airborne") hero.transform.localRotation = Quaternion.identity;
                bool seated = player is { IsRiding: true } && !dead;
                hero.SetRidingPose(seated ? player!.ExpeditionSeat : Vector3.zero, seated);
                hero.Advance(Pose, delta, speed, heroGaze, heroRaise, visualVelocity.magnitude);
                if (!dead && weaponSocket.Find("Ash Guard Sword").gameObject.activeInHierarchy)
                    hero.FitSword(weaponSocket, rightGrip!, phase != AttackPhase.Idle);
            }
            PoseApplied?.Invoke();

            bool activeBlade = phase == AttackPhase.Active && Pose != "Death" && Pose != "Dodge" && !inAir;
            if (fieldEnemy != null)
                bladeTrail.transform.position = (fieldEnemy.BladeTip ?? fieldEnemy.WeaponSocket ?? weaponSocket).position;
            bladeTrail.emitting = activeBlade;
            if (enemy == null)
            {
                if (importedBladeTip == null && weaponSocket.Find("Nocturne equipped visual") is { } imported)
                    foreach (var point in imported.GetComponentsInChildren<Transform>(true))
                        if (point.name == "BladeTip") { importedBladeTip = point; break; }
                if (Reviewed?.SwordTip is { } reviewedTip)
                    bladeTrail.transform.position = reviewedTip.position;
                else if (importedBladeTip != null && importedBladeTip.gameObject.activeInHierarchy)
                    bladeTrail.transform.position = importedBladeTip.position;
                else
                    bladeTrail.transform.localPosition = authoredTrailPosition;
            }
            bool windup = enemy != null && phase == AttackPhase.Windup;
            if (enemy != null)
            {
                if (windup && attack?.ActiveDefinition is { } warning)
                    UpdateWindupRing(warning, attack.SwingDirection);
                else battleEffects?.StopMeleeWarning(this);
            }
            if (windup || Time.time < hitUntil || presentationTint)
            {
                bool flashed = Time.time - impactAt < .075f;
                Color tint = flashed ? new Color(1f,.59f,.25f) * Mathf.Lerp(.7f,1.1f,recoilStrength / 2f) :
                    windup ? new Color(1f, 0.23f, 0.025f) * 1.45f :
                    Time.time < hitUntil ? new Color(0.78f, 0.33f, 0.12f) : Color.black;
                foreach (Renderer renderer in renderers)
                {
                    Material material = renderer.sharedMaterial;
                    renderer.GetPropertyBlock(properties);
                    properties.SetColor(baseColor, Color.Lerp(material.GetColor(baseColor), tint,
                        flashed ? .64f : windup ? 0.58f : tint != Color.black ? 0.42f : 0f));
                    properties.SetColor(emissionColor, tint == Color.black ? material.GetColor(emissionColor) : tint);
                    renderer.SetPropertyBlock(properties);
                }
                presentationTint = tint != Color.black;
            }
            if (Pose is "Dodge" or "Jump" or "Airborne" or "Death")
            {
                bladeTrail.Clear();
                battleEffects?.ClearRibbons(this);
            }
        }

        private static void SetWeaponRenderers(Transform? root, bool visible)
        {
            if (root == null) return;
            foreach (var part in root.GetComponentsInChildren<MeshRenderer>(true)) part.enabled = visible;
        }

        private void UpdateWindupRing(MeleeAttackDefinition definition, Vector3 direction)
        {
            bool heavy = definition.name is "BeaconSlam" or "FieldCleave" || definition.ImpactStrength >= .65f;
            float readiness = Mathf.Clamp01(phaseClock / Mathf.Max(.001f, definition.Spec.Windup));
            (battleEffects ??= CombatVfx.For(this)).MeleeWarning(this, direction, definition, heavy, readiness, fieldFighter?.WarningSurface);
        }

        private void ApplyPose(float speed, AttackPhase phase)
        {
            float gait = Mathf.Sin(motionClock);
            float stride = Mathf.Clamp01(speed / 6f);
            bool riding = player is { IsRiding: true } && Pose != "Death";
            float y = Pose == "Run" ? Mathf.Abs(gait) * 0.07f : Mathf.Sin(motionClock) * 0.016f;
            float yaw = 0f, pitch = 0f, roll = 0f;
            Vector3 right = new(14f - gait * 24f * stride, -10f, 8f);
            Vector3 left = new(6f + gait * 28f * stride, 8f, -10f);
            float step = gait * 36f * stride;
            Vector3 stance = enemy != null ? new Vector3(.43f,.50f,.75f) : new Vector3(.40f,-.25f,.88f);
            if (Pose == "Run") stance = new Vector3(.43f,-.19f,.88f);
            if (Pose == "Jump" || Pose == "Airborne") stance = new Vector3(.53f,.10f,.84f);
            if (Pose == "Dodge") stance = new Vector3(.70f,.08f,.70f);
            Vector3? bladeWorld = null;
            Vector3? armWorld = null;
            switch (Pose)
            {
                case "Death":
                    float fall = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(poseClock * 3.7f));
                    roll = (enemy != null ? 1f : -1f) * fall * 88f;
                    y = fall * 0.46f;
                    right = new Vector3(-35f, 24f, 20f);
                    left = new Vector3(12f, 14f, -36f);
                    step = 7f;
                    break;
                case "Riding":
                    y = .026f * Mathf.Abs(gait);
                    pitch = 5f;
                    right = new Vector3(-56f, -10f, 12f);
                    left = new Vector3(-55f, 10f, -12f);
                    step = -24f;
                    break;
                case "Dodge":
                    float lunge = Mathf.Sin(Mathf.Clamp01(poseClock * 3f) * Mathf.PI);
                    pitch = 18f + 26f * lunge;
                    y = 0.07f + 0.035f * lunge;
                    right = new Vector3(25f, -6f, 28f);
                    left = new Vector3(-67f, 12f, -20f);
                    step = -38f;
                    break;
                case "Jump":
                case "Airborne":
                    pitch = Pose == "Jump" ? -12f : 13f;
                    right = new Vector3(-54f, 0f, 31f);
                    left = new Vector3(-45f, 0f, -30f);
                    step = -28f;
                    break;
                case "Land":
                    y = -0.13f * (1f - Mathf.Clamp01(poseClock / 0.14f));
                    pitch = 15f;
                    step = 14f;
                    break;
                case "Hit":
                    roll = -13f * (1f - Mathf.Clamp01(poseClock * 7f));
                    right.x = -28f;
                    left.x = -31f;
                    step = 0f;
                    break;
            }

            if (phase != AttackPhase.Idle && attack != null && Pose is "Slash" or "Sweep" or "Heavy Slash" or "Triple Slash" or "Raider Swing")
            {
                Vector3 aim = attack.SwingDirection;
                float side = Pose == "Triple Slash" && ((swingWindow + (phase == AttackPhase.Windup ? 1 : 0)) & 1) == 1 ? -1f : 1f;
                bool overhead = Pose is "Heavy Slash" or "Raider Swing";
                float width = Pose == "Sweep" ? 78f : 49f;
                float windup = Mathf.SmoothStep(0f, 1f, phaseClock / Mathf.Max(.06f, windupDuration));
                float active = Mathf.SmoothStep(0f, 1f, phaseClock / .10f);
                float recovery = Mathf.SmoothStep(0f, 1f, phaseClock / .21f);
                float angle = phase == AttackPhase.Windup ? side * Mathf.Lerp(24f, width, windup) :
                    phase == AttackPhase.Active ? side * Mathf.Lerp(width, -width, active) :
                    side * Mathf.Lerp(-width, 24f, recovery);
                float elevation = overhead ? (phase == AttackPhase.Windup ? Mathf.Lerp(-12f, 73f, windup) :
                    phase == AttackPhase.Active ? Mathf.Lerp(57f, -23f, active) :
                    Mathf.Lerp(-23f, -13f, recovery)) : -8f + (side < 0f ? -13f : 0f);
                if (riding && phase == AttackPhase.Active) elevation -= 27f;

                yaw = Vector3.SignedAngle(transform.forward, aim, Vector3.up) + angle * .32f;
                pitch = overhead && phase == AttackPhase.Active ? active * 10f : 0f;
                Vector3 outward = Vector3.Cross(Vector3.up, aim);
                Vector3 hand = aim * (overhead && phase == AttackPhase.Windup ? .30f : .62f) + outward * .24f +
                    Vector3.up * (overhead && phase == AttackPhase.Windup ? Mathf.Lerp(-.67f,.34f,windup) : riding ? -.53f : -.39f);
                Vector3 heading = Quaternion.AngleAxis(angle, Vector3.up) * aim;
                bladeWorld = Quaternion.AngleAxis(-elevation, Vector3.Cross(Vector3.up, heading)) * heading;
                armWorld = hand;
                left = new Vector3(-24f, 14f, -25f);
                step *= .33f;
            }

            Quaternion body = Quaternion.Euler(pitch, yaw, roll);
            Vector3 offset = new(0f, y, 0f);
            if (riding) offset += player!.ExpeditionSeat;
            Quaternion headTurn = restHead;
            float response = 0f;
            float age = Time.time - impactAt;
            if (age < ImpactRecovery)
            {
                float remaining = 1f - age / ImpactRecovery;
                response = recoilStrength * remaining * remaining;
                Vector3 axis = Vector3.Cross(Vector3.up,recoilDirection);
                float twitch = Mathf.Cos(age * 96f) * Mathf.Exp(-age * 24f) * response;
                offset += recoilDirection * (.17f * response) + axis * (.029f * twitch);
                body = Quaternion.AngleAxis(18f * response + 3.5f * twitch, axis) * body;
                headTurn = Quaternion.AngleAxis(14f * response + 4f * twitch, Quaternion.Inverse(body) * axis) * restHead;
                right += new Vector3(-13f * response, 4f * twitch, 18f * response);
                left += new Vector3(-25f * response, -4f * twitch, -22f * response);
            }
            poseRoot.localPosition = offset;
            poseRoot.localRotation = body;
            head.localRotation = headTurn;
            rightArm.localRotation = armWorld.HasValue ?
                Quaternion.FromToRotation(Vector3.down, poseRoot.InverseTransformDirection(armWorld.Value)) *
                    Quaternion.Euler(-8f * response, 0f, 20f * response) :
                Quaternion.Euler(right);
            Vector3 blade = (bladeWorld ?? poseRoot.TransformDirection(stance)).normalized;
            Vector3 flat = Vector3.Cross(poseRoot.right, blade);
            if (flat.sqrMagnitude < .001f) flat = Vector3.Cross(poseRoot.forward, blade);
            weaponSocket.rotation = Quaternion.LookRotation(flat, blade);
            leftArm.localRotation = Quaternion.Euler(left);
            rightLeg.localRotation = riding ? Quaternion.Euler(-26f, 0f, 16f) : Quaternion.Euler(step, 0f, 0f);
            leftLeg.localRotation = riding ? Quaternion.Euler(-26f, 0f, -16f) : Quaternion.Euler(-step * .82f, 0f, 0f);
        }

        private string StyleName(MeleeAttackDefinition? definition)
        {
            if (enemy != null) return "Raider Swing";
            if (definition != null && definition == sweep) return "Sweep";
            if (definition != null && definition == heavy) return "Heavy Slash";
            return definition != null && definition == triple ? "Triple Slash" : "Slash";
        }

        private void OnImpact(MeleeImpact impact)
        {
            if (!(impact.Strength > 0f) || impact.Damage.AppliedDamage <= 0f) return;
            ImpactCount++;
            LastImpactPoint = impact.Point;
            recoilDirection = transform.InverseTransformDirection(impact.Direction).normalized;
            recoilStrength = impact.Strength;
            impactAt = Time.time;


        }

        private void OnContact(DamageResult result)
        {
            if (contactShown || result.AppliedDamage <= 0f) return;
            contactShown = true;
            contactDefinition = attack?.ActiveDefinition;
        }

        private void OnWindow(MeleeAttackDefinition definition, int index, Vector3 direction)
        {
            swingWindow = index;
            contactShown = false;
            EmittedWindows++;
            bool hostile = enemy != null;
            var effect = battleEffects ??= CombatVfx.For(this);
            var look = hostile
                ? new CombatVfxProfile(definition.name is "BeaconSlam" or "FieldCleave" ? FxForm.Heavy : FxForm.Cut,
                    new Color(1f,.40f,.14f), .29f,.24f, 16)
                : CombatVfxProfiles.Melee(PresentationKey(definition), index);
            effect.StyleTrail(bladeTrail, look);
            effect.Swing(this, transform.position + Vector3.up * definition.OriginHeight, direction, definition, look, index, hostile);
        }

        private string PresentationKey(MeleeAttackDefinition definition)
        {
            if (definition.CultivatedArt != null) return definition.CultivatedArt.id;
            if (definition == sweep) return "swordsman.sweep";
            if (definition == heavy) return "swordsman.heavy";
            if (definition == triple) return "swordsman.triple";
            return "swordsman.slash";
        }

        private void OnHit(DamageResult result)
        {
            hitUntil = Time.time + 0.14f;
            if (result.AppliedDamage <= 0f)
            {
                return;
            }
            LastDamageShown = result.AppliedDamage;
            var label = new GameObject("Damage result");
            label.transform.SetParent(transform, true);
            var tmp = label.AddComponent<TextMeshPro>();
            string amount = result.AppliedDamage.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            tmp.text = result.WeakPointMultiplier > 1f ? Felix.Runtime.UI.GameLanguage.Format("combat.weakHit",amount) : amount;
            tmp.fontSize = 4.3f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = player != null ? new Color(1f, 0.41f, 0.33f) : new Color(1f, 0.86f, 0.60f);
            if (result.WeakPointMultiplier > 1f) tmp.color = new Color(1f,.73f,.23f);
            tmp.rectTransform.sizeDelta = new Vector2(result.WeakPointMultiplier > 1f ? 3.2f : 1.4f, 0.5f);
            tmp.sortingOrder = 4;
            float height = TryGetComponent<Felix.Runtime.Adventure.FieldFighter>(out var fighter) && fighter.Profile.height > 0 ?
                fighter.Profile.height + .15f : 1.95f;
            Vector3 point = transform.position + Vector3.up * (height + .09f * (numbers.Count % 3));
            label.transform.position = point;
            numbers.Add(new Number(tmp, point, Time.time));
        }

        private void UpdateEffects()
        {
            for (int i = numbers.Count - 1; i >= 0; i--)
            {
                Number number = numbers[i];
                float t = (Time.time - number.Start) / 0.75f;
                if (t >= 1f)
                {
                    Destroy(number.Text.gameObject);
                    numbers.RemoveAt(i);
                    continue;
                }
                Camera view = Camera.main;
                number.Text.transform.SetPositionAndRotation(number.Origin + Vector3.up * t * 0.67f,
                    view != null ? view.transform.rotation : Quaternion.identity);
                Color color = number.Text.color;
                color.a = Mathf.Clamp01(2f - 2f * t);
                number.Text.color = color;
            }
        }

        private void ResetPose()
        {
            if (battleEffects != null)
            {
                battleEffects.ClearRibbons(this);
                battleEffects.StopMeleeWarning(this);
            }
            foreach (Number number in numbers)
            {
                if (number.Text != null) Destroy(number.Text.gameObject);
            }
            numbers.Clear();
            impactAt = float.NegativeInfinity;
            recoilStrength = 0f;
            ImpactCount = 0;
            LastImpactPoint = Vector3.zero;
            if (head != null) head.localRotation = restHead;
            if (bladeTrail != null)
            {
                bladeTrail.emitting = false;
                bladeTrail.Clear();
            }
            oldPosition = transform.position;
            Pose = "Idle";
            previousPhase = AttackPhase.Idle;
            poseClock = 0f;
            phaseClock = 0f;
            swingWindow = -1;
            contactShown = false;
            contactDefinition = null;
            hitUntil = 0f;
            LastDamageShown = 0f;
            EmittedWindows = 0;
        }

        private readonly struct Number
        {
            public Number(TextMeshPro text, Vector3 origin, float start)
            {
                Text = text;
                Origin = origin;
                Start = start;
            }
            public TextMeshPro Text { get; }
            public Vector3 Origin { get; }
            public float Start { get; }
        }
    }
}
