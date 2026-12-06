#nullable enable

using System;
using Felix.Core.Movement;
using Felix.Data;
using Felix.Runtime.Cameras;
using Felix.Runtime.Combat;
using Felix.Runtime.Input;
using Felix.Runtime.Presentation;
using UnityEngine;

namespace Felix.Runtime.Characters
{
    internal enum PlayerAirPhase { Grounded, Takeoff, Rising, Falling }

    [DefaultExecutionOrder(0)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonPlayerController : MonoBehaviour
    {
        [SerializeField] private CharacterMovementConfig? movementConfig;
        [SerializeField] private Camera? gameplayCamera;

        private const float RidingSprintMultiplier = 1.50f;
        private const float RidingSprintDuration = .39f;
        private const float RidingSprintCooldown = .62f;
        private CharacterController? characterController;
        private CombatantBehaviour? combatState;
        private IPlayerMovementInputSource? inputSource;
        private Camera? lastCamera;
        private ThirdPersonCameraRig? cameraRig;
        private CharacterMovementMotor? motor;
        private const float RidingStepHeight = .55f;
        private float groundedStepOffset;
        private Vector3 mountedVelocity;
        private float takeoffSpeed;
        private float turnSpeed, moveSpeed;
        private float expeditionSpeed = 1f;
        private float ridingSprintRemaining, ridingSprintCooldown, mountedHorizontalSpeed;
        private Vector3 ridingSprintDirection;
        private Quaternion targetRotation = Quaternion.identity;
        private bool combatInputLocked;
        private float strideDistance;
        private float airTime;
        private bool jumpedFromGround;
        internal bool ShoulderAim { get; set; }
        internal float AimMovementScale { get; set; } = 1f;
        internal Func<bool>? BeforeFootDodge { get; set; }
        internal Action? BeforeFootTravel { get; set; }
        internal float? PrimaryTravelRemaining { get; set; }
        internal Func<Vector3,Vector3,Vector3>? WorldMovementFilter { get; set; }

        public CharacterMovementState State => motor?.State ?? CharacterMovementState.Idle;
        public bool IsGrounded => motor is { IsGrounded: true };
        public float HorizontalSpeed => IsRiding ? mountedHorizontalSpeed : motor?.HorizontalSpeed ?? 0f;
        public float DodgeCooldownRemaining => motor?.DodgeCooldownRemaining ?? 0f;
        public bool IsDodging => motor?.IsDodging ?? false;
        internal float ActualHorizontalSpeed { get; private set; }
        internal float LandingSpeed { get; private set; }
        internal PlayerAirPhase AirPhase { get; private set; }
        internal float ExpeditionSpeed
        {
            get => expeditionSpeed;
            set
            {
                if (expeditionSpeed == value) return;
                expeditionSpeed = value;
                ResetRidingSprint();
            }
        }
        internal Vector3 ExpeditionSeat { get; set; }
        internal bool IsRiding => ExpeditionSpeed > 1f;
        public event Action? PositionReset;

        internal void SetCombatInputLocked(bool locked)
        {
            combatInputLocked = locked;
            if (locked) ActualHorizontalSpeed = LandingSpeed = 0f;
        }

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
            if (characterController == null)
            {
                throw new InvalidOperationException("ThirdPersonPlayerController requires a CharacterController.");
            }

            string error = string.Empty;
            if (movementConfig == null || !movementConfig.Validate(out error))
            {
                throw new InvalidOperationException($"Character movement configuration is invalid: {error}");
            }

            CharacterMovementSettings settings = movementConfig.CreateSettings();
            motor = new CharacterMovementMotor(settings);
            groundedStepOffset = characterController.stepOffset;
            turnSpeed = settings.TurnSpeed;
            moveSpeed = settings.MoveSpeed;
            inputSource = GetComponent<IPlayerMovementInputSource>();
            motor.Reset(ToMovementVector(transform.forward));
            targetRotation = transform.rotation;
        }

        private void OnEnable()
        {
            if (characterController != null)
            {
                characterController.enabled = true;
            }

            motor?.Reset(ToMovementVector(transform.forward));
            targetRotation = transform.rotation;
        }

        private void OnDisable()
        {
            ResetRidingSprint();
            ResetMotionPresentation();
            if (characterController != null)
            {
                characterController.stepOffset = groundedStepOffset;
                characterController.enabled = false;
            }
        }

        private void Update()
        {
            if (!HitStopController.IsFrozen && Time.deltaTime > 0f &&
                motor != null && characterController != null && characterController.enabled)
            {
                Tick(inputSource?.Read() ?? PlayerMovementInput.None, Time.deltaTime);
            }
        }

        public void Tick(PlayerMovementInput input, float delta)
        {
            if (combatInputLocked || motor == null || characterController == null || !characterController.enabled)
            {
                return;
            }

            delta = Mathf.Clamp(MovementMath.Sanitize(delta), 0f, CharacterMovementMotor.MaximumStepTime);
            bool riding = IsRiding;
            MovementCameraFrame camera = ReadCameraFrame();
            if (combatState == null) TryGetComponent(out combatState);
            float movement = combatState?.State?.Statuses.MovementScale ?? 1f;
            if (riding)
            {
                ridingSprintCooldown = Mathf.Max(0f, ridingSprintCooldown - delta);
                if (input.DodgePressed && !input.JumpPressed && IsGrounded && movement > 0f && ridingSprintCooldown <= 0f)
                {
                    ridingSprintDirection = input.Move.Magnitude > .0001f ?
                        ToUnityVector(MovementMath.HorizontalDirection(input.Move, camera.Forward, camera.Right)) :
                        Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    ridingSprintRemaining = RidingSprintDuration;
                    ridingSprintCooldown = RidingSprintCooldown;
                }
                // The same button is a foot dodge outside a mount.
                if (input.DodgePressed) input = new PlayerMovementInput(input.Move, jumpPressed: input.JumpPressed);
            }
            else if (input.DodgePressed && motor.IsGrounded && !motor.IsDodging &&
                     motor.DodgeCooldownRemaining <= delta && BeforeFootDodge?.Invoke() == false)
                input = new PlayerMovementInput(input.Move, jumpPressed: input.JumpPressed);
            if (!riding && PrimaryTravelRemaining.HasValue && input.Move.Magnitude > .0001f)
                BeforeFootTravel?.Invoke();
            bool startedOnGround = motor.IsGrounded;
            bool startedDodging = motor.IsDodging;
            if (riding && startedOnGround) takeoffSpeed = mountedHorizontalSpeed;
            MovementStepResult result = motor.Step(input, camera, startedOnGround, delta);
            bool tookOff = startedOnGround && !motor.IsGrounded && result.VerticalVelocity > 0f;
            // Don't let the controller step onto obstacles while under jump/fall physics.
            float groundStep = riding ? Mathf.Max(groundedStepOffset, RidingStepHeight) : groundedStepOffset;
            float stepOffset = motor.IsGrounded ? groundStep : 0f;
            if (characterController.stepOffset != stepOffset)
            {
                characterController.stepOffset = stepOffset;
            }

            Vector3 planarVelocity = ToUnityVector(result.PlanarVelocity);
            bool canSprint = riding && IsGrounded && movement > 0f;
            if (!canSprint) ridingSprintRemaining = 0f;
            float ridingSpeed = ExpeditionSpeed;
            if (canSprint && inputSource is PlayerInputAdapter { RidingSprintHeld: true })
                ridingSpeed *= RidingSprintMultiplier;
            bool dodgeMotion = !riding && movement > 0f &&
                (startedDodging || result.Dodging || result.DodgeDistance > 0f);
            float moveScale = AimMovementScale * movement * ridingSpeed;
            float burstTime = Mathf.Min(delta, ridingSprintRemaining);
            float burstSpeed = moveSpeed * ExpeditionSpeed * RidingSprintMultiplier * AimMovementScale * movement;
            float burstStart = 1f - ridingSprintRemaining / RidingSprintDuration;
            float burstEnd = burstStart + burstTime / RidingSprintDuration;
            float burstDistance = burstSpeed * RidingSprintDuration *
                (CharacterMovementMotor.BurstProgress(burstEnd, .22f) - CharacterMovementMotor.BurstProgress(burstStart, .22f));
            Vector3 displacement = dodgeMotion ? planarVelocity.normalized * result.DodgeDistance :
                planarVelocity * (moveScale * (delta - burstTime)) + ridingSprintDirection * burstDistance;
            ridingSprintRemaining -= burstTime;
            if (riding && !motor.IsGrounded && movement > 0f)
            {
                // Carry actual ground speed over a ledge or into a jump, including a standing Shift burst.
                Vector3 airTarget = mountedVelocity;
                if (input.Move.Magnitude > .0001f)
                {
                    float cruisingSpeed = Mathf.Max(takeoffSpeed, planarVelocity.magnitude * moveScale);
                    airTarget = planarVelocity.normalized * cruisingSpeed;
                }
                displacement = Vector3.MoveTowards(mountedVelocity, airTarget, moveSpeed * delta) * delta;
            }
            if (!riding && !dodgeMotion && PrimaryTravelRemaining is { } travel)
                displacement = Vector3.ClampMagnitude(displacement, travel);
            displacement.y = result.VerticalDisplacement;
            Vector3 beforeMotion = transform.position;
            CollisionFlags contacts = characterController.Move(WorldMovementFilter?.Invoke(beforeMotion,displacement) ?? displacement);
            motor.ApplyContacts((contacts & CollisionFlags.Below) != 0, (contacts & CollisionFlags.Above) != 0);
            Vector3 travelled = transform.position - beforeMotion;
            if (PrimaryTravelRemaining is { } remainingTravel && !riding && !dodgeMotion)
                PrimaryTravelRemaining = Mathf.Max(0f, remainingTravel - Vector3.ProjectOnPlane(travelled, Vector3.up).magnitude);
            UpdateLocomotion(tookOff, result.VerticalVelocity, travelled, delta);
            if (riding)
            {
                mountedVelocity = delta > 0f ? Vector3.ProjectOnPlane(travelled, Vector3.up) / delta : Vector3.zero;
                mountedHorizontalSpeed = mountedVelocity.magnitude;
                if (!IsGrounded || (contacts & CollisionFlags.Sides) != 0 && burstTime > 0f &&
                    Vector3.Dot(travelled, ridingSprintDirection) < burstDistance * .35f)
                    ridingSprintRemaining = 0f;
            }
            PlayFootstep(travelled);

            Vector3 facing = burstTime > 0f ? ridingSprintDirection : ToUnityVector(result.FacingDirection);
            bool steering = input.Move.Magnitude > .0001f || burstTime > 0f || dodgeMotion;
            if (ShoulderAim) facing = Vector3.ProjectOnPlane(ToUnityVector(camera.Forward), Vector3.up);
            if ((ShoulderAim || steering) && facing.sqrMagnitude > 0.0001f)
            {
                targetRotation = Quaternion.LookRotation(facing, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnSpeed * delta);
            }
        }

        internal void StepSkill(Vector3 aim, float distance)
        {
            Vector3 planar = Vector3.ProjectOnPlane(aim, Vector3.up);
            if (characterController == null || !characterController.enabled || !IsGrounded || distance == 0 ||
                planar.sqrMagnitude < .001f) return;
            var displacement = planar.normalized * distance;
            characterController.Move(WorldMovementFilter?.Invoke(transform.position,displacement) ?? displacement);
        }

        public void ResetAt(Vector3 position, Vector3 facing)
        {
            ResetRidingSprint();
            ResetMotionPresentation();
            PrimaryTravelRemaining = null;
            strideDistance = 0f;
            characterController!.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing, Vector3.up));
            motor!.Reset(ToMovementVector(facing));
            characterController.enabled = true;
            targetRotation = transform.rotation;
            PositionReset?.Invoke();
        }

        private void UpdateLocomotion(bool tookOff, float verticalBeforeContact, Vector3 moved, float delta)
        {
            ActualHorizontalSpeed = delta > 0f ? Vector3.ProjectOnPlane(moved, Vector3.up).magnitude / delta : 0f;
            LandingSpeed = 0f;
            if (IsGrounded)
            {
                if (airTime >= .07f && verticalBeforeContact < -1.25f)
                    LandingSpeed = -verticalBeforeContact;
                airTime = 0f;
                jumpedFromGround = false;
                AirPhase = PlayerAirPhase.Grounded;
                return;
            }
            if (tookOff) jumpedFromGround = true;
            airTime += delta;
            AirPhase = VerticalVelocity > 0f
                ? jumpedFromGround && airTime < .14f ? PlayerAirPhase.Takeoff : PlayerAirPhase.Rising
                : PlayerAirPhase.Falling;
        }

        private float VerticalVelocity => motor?.VerticalVelocity ?? 0f;

        private void ResetMotionPresentation()
        {
            ActualHorizontalSpeed = LandingSpeed = airTime = 0f;
            jumpedFromGround = false;
            AirPhase = PlayerAirPhase.Grounded;
        }

        private void ResetRidingSprint()
        {
            ridingSprintRemaining = ridingSprintCooldown = mountedHorizontalSpeed = 0f;
            ridingSprintDirection = mountedVelocity = Vector3.zero;
            takeoffSpeed = 0f;
        }

        private void PlayFootstep(Vector3 travelled)
        {
            if (!IsGrounded || IsDodging || IsRiding)
            {
                strideDistance = 0f;
                return;
            }
            travelled.y = 0f;
            strideDistance += travelled.magnitude;
            if (strideDistance < 1.38f || FelixAudio.Instance is not { } audio) return;
            strideDistance %= 1.38f;
            Vector3 feet = transform.position;
            bool earth = Physics.Raycast(feet + Vector3.up * .35f, Vector3.down, out RaycastHit floor, .8f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && floor.collider.name == "Moss terraces";
            audio.Play(earth ? AudioCue.DirtStep : AudioCue.StoneStep, feet, .48f, repeatDelay: .12f);
        }

        private MovementCameraFrame ReadCameraFrame()
        {
            Camera? camera = gameplayCamera != null ? gameplayCamera : Camera.main;
            if (camera == null)
            {
                return MovementCameraFrame.Identity;
            }

            if (camera != lastCamera)
            {
                lastCamera = camera;
                cameraRig = camera.GetComponent<ThirdPersonCameraRig>();
            }

            if (cameraRig != null && cameraRig.isActiveAndEnabled && cameraRig.Target == this)
            {
                return cameraRig.MovementFrame;
            }

            return new MovementCameraFrame(ToMovementVector(camera.transform.forward),
                ToMovementVector(camera.transform.right));
        }

        private static MovementVector3 ToMovementVector(Vector3 value)
        {
            return new MovementVector3(value.x, value.y, value.z);
        }

        private static Vector3 ToUnityVector(MovementVector3 value)
        {
            return new Vector3(value.X, value.Y, value.Z);
        }
    }
}
