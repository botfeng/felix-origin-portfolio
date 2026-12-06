using System;

namespace Felix.Core.Movement
{
    public enum CharacterMovementState
    {
        Idle,
        Move,
        Dodge,
        Airborne
    }

    public readonly struct PlayerMovementInput
    {
        public PlayerMovementInput(MovementVector2 move, bool jumpPressed = false, bool dodgePressed = false)
        {
            Move = MovementMath.Normalize(move);
            JumpPressed = jumpPressed;
            DodgePressed = dodgePressed;
        }

        public MovementVector2 Move { get; }
        public bool JumpPressed { get; }
        public bool DodgePressed { get; }
        public static PlayerMovementInput None => default;
    }

    public readonly struct MovementCameraFrame
    {
        public MovementCameraFrame(MovementVector3 forward, MovementVector3 right)
        {
            Forward = forward;
            Right = right;
        }

        public MovementVector3 Forward { get; }
        public MovementVector3 Right { get; }
        public static MovementCameraFrame Identity => new(MovementVector3.Forward, MovementVector3.Right);
    }

    public readonly struct CharacterMovementSettings
    {
        public CharacterMovementSettings(float moveSpeed, float turnSpeed, float acceleration,
            float deceleration, float gravity, float terminalFallSpeed, float dodgeSpeed, float dodgeDuration,
            float dodgeCooldown, float jumpHeight, float airControlFactor)
        {
            MoveSpeed = moveSpeed;
            TurnSpeed = turnSpeed;
            Acceleration = acceleration;
            Deceleration = deceleration;
            Gravity = gravity;
            TerminalFallSpeed = terminalFallSpeed;
            DodgeSpeed = dodgeSpeed;
            DodgeDuration = dodgeDuration;
            DodgeCooldown = dodgeCooldown;
            JumpHeight = jumpHeight;
            AirControlFactor = airControlFactor;
        }

        public float MoveSpeed { get; }
        public float TurnSpeed { get; }
        public float Acceleration { get; }
        public float Deceleration { get; }
        public float Gravity { get; }
        public float TerminalFallSpeed { get; }
        public float DodgeSpeed { get; }
        public float DodgeDuration { get; }
        public float DodgeCooldown { get; }
        public float JumpHeight { get; }
        public float AirControlFactor { get; }
        public float InitialJumpSpeed => (float)Math.Sqrt(2d * Gravity * JumpHeight);

        public bool IsValid(out string error)
        {
            if (!Positive(MoveSpeed, nameof(MoveSpeed), out error)
                || !Positive(TurnSpeed, nameof(TurnSpeed), out error)
                || !Positive(Acceleration, nameof(Acceleration), out error)
                || !Positive(Deceleration, nameof(Deceleration), out error)
                || !Positive(Gravity, nameof(Gravity), out error)
                || !Positive(TerminalFallSpeed, nameof(TerminalFallSpeed), out error)
                || !Positive(DodgeSpeed, nameof(DodgeSpeed), out error)
                || !Positive(DodgeDuration, nameof(DodgeDuration), out error)
                || !NonNegative(DodgeCooldown, nameof(DodgeCooldown), out error)
                || !Positive(JumpHeight, nameof(JumpHeight), out error)
                || !Positive(InitialJumpSpeed, nameof(InitialJumpSpeed), out error)
                || !NonNegative(AirControlFactor, nameof(AirControlFactor), out error))
            {
                return false;
            }

            if (AirControlFactor > 1f)
            {
                error = "Air control factor must be between zero and one.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool Positive(float value, string name, out string error)
        {
            if (!MovementMath.IsFinite(value) || value <= 0f)
            {
                error = $"{name} must be a finite positive value.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool NonNegative(float value, string name, out string error)
        {
            if (!MovementMath.IsFinite(value) || value < 0f)
            {
                error = $"{name} must be a finite non-negative value.";
                return false;
            }

            error = string.Empty;
            return true;
        }
    }

    public readonly struct MovementStepResult
    {
        public MovementStepResult(CharacterMovementState state, MovementVector3 planarVelocity, float verticalVelocity,
            float verticalDisplacement,
            MovementVector3 facingDirection, float dodgeCooldownRemaining, bool dodging, float dodgeDistance = 0f)
        {
            State = state;
            PlanarVelocity = planarVelocity;
            VerticalVelocity = verticalVelocity;
            VerticalDisplacement = verticalDisplacement;
            FacingDirection = facingDirection;
            DodgeCooldownRemaining = dodgeCooldownRemaining;
            Dodging = dodging;
            DodgeDistance = dodgeDistance;
        }

        public CharacterMovementState State { get; }
        public MovementVector3 PlanarVelocity { get; }
        public float VerticalVelocity { get; }
        public float VerticalDisplacement { get; }
        public MovementVector3 FacingDirection { get; }
        public float DodgeCooldownRemaining { get; }
        public bool Dodging { get; }
        public float DodgeDistance { get; }
        public float HorizontalSpeed => PlanarVelocity.HorizontalMagnitude;
    }

    public sealed class CharacterMovementMotor
    {
        public const float MaximumStepTime = 0.1f;

        private readonly CharacterMovementSettings settings;
        private MovementVector3 planarVelocity;
        private MovementVector3 facingDirection = MovementVector3.Forward;
        private MovementVector3 dodgeDirection = MovementVector3.Forward;
        private float verticalVelocity;
        private float dodgeTimeRemaining;
        private float dodgeCooldownRemaining;
        private bool isGrounded;

        public CharacterMovementMotor(CharacterMovementSettings settings)
        {
            if (!settings.IsValid(out string error))
            {
                throw new ArgumentException(error, nameof(settings));
            }

            this.settings = settings;
        }

        public CharacterMovementState State { get; private set; } = CharacterMovementState.Idle;
        public float HorizontalSpeed => planarVelocity.HorizontalMagnitude;
        public float VerticalVelocity => verticalVelocity;
        public float DodgeCooldownRemaining => dodgeCooldownRemaining;
        public bool IsDodging => dodgeTimeRemaining > 0f;
        public bool IsGrounded => isGrounded;
        public MovementVector3 FacingDirection => facingDirection;

        public void Reset(MovementVector3 facingDirection)
        {
            planarVelocity = MovementVector3.Zero;
            this.facingDirection = MovementMath.NormalizeHorizontal(facingDirection, MovementVector3.Forward);
            dodgeDirection = this.facingDirection;
            verticalVelocity = 0f;
            dodgeTimeRemaining = 0f;
            dodgeCooldownRemaining = 0f;
            isGrounded = false;
            State = CharacterMovementState.Airborne;
        }

        public void ApplyContacts(bool grounded, bool hitCeiling)
        {
            bool rising = verticalVelocity > 0f;
            isGrounded = grounded && !rising;
            if ((rising && hitCeiling) || (isGrounded && verticalVelocity < 0f))
            {
                verticalVelocity = 0f;
            }

            UpdateState();
        }

        public MovementStepResult Step(PlayerMovementInput input, MovementCameraFrame camera, bool grounded, float delta)
        {
            delta = Math.Clamp(MovementMath.Sanitize(delta), 0f, MaximumStepTime);
            isGrounded = grounded;
            dodgeCooldownRemaining = Math.Max(0f, dodgeCooldownRemaining - delta);

            MovementVector3 requestedDirection = MovementMath.HorizontalDirection(input.Move, camera.Forward, camera.Right);
            if (input.DodgePressed && CanDodge)
            {
                dodgeDirection = input.Move.Magnitude > 0.0001f
                    ? requestedDirection
                    : MovementMath.NormalizeHorizontal(facingDirection, MovementVector3.Forward);
                dodgeTimeRemaining = settings.DodgeDuration;
                dodgeCooldownRemaining = settings.DodgeCooldown;
                facingDirection = dodgeDirection;
                planarVelocity = dodgeDirection * settings.DodgeSpeed;
            }

            if (input.JumpPressed && isGrounded && !IsDodging)
            {
                isGrounded = false;
                verticalVelocity = settings.InitialJumpSpeed;
            }

            bool movedInDodge = IsDodging;
            float dodgeDistance = 0f;
            if (movedInDodge)
            {
                float start = 1f - dodgeTimeRemaining / settings.DodgeDuration;
                dodgeTimeRemaining = Math.Max(0f, dodgeTimeRemaining - delta);
                float end = 1f - dodgeTimeRemaining / settings.DodgeDuration;
                dodgeDistance = settings.DodgeSpeed * settings.DodgeDuration *
                    (BurstProgress(end, .45f) - BurstProgress(start, .45f));
                planarVelocity = dodgeDirection * settings.DodgeSpeed;
            }
            else
            {
                UpdatePlanarVelocity(input.Move.Magnitude > 0.0001f, requestedDirection, delta);
            }

            float verticalDisplacement;
            if (isGrounded && !IsDodging)
            {
                verticalVelocity = -2f;
                verticalDisplacement = verticalVelocity * delta;
            }
            else
            {
                float previousVerticalVelocity = verticalVelocity;
                verticalVelocity = Math.Max(-settings.TerminalFallSpeed,
                    verticalVelocity - settings.Gravity * delta);
                verticalDisplacement = (previousVerticalVelocity + verticalVelocity) * (0.5f * delta);
            }

            UpdateState();
            var result = new MovementStepResult(State, planarVelocity, verticalVelocity, verticalDisplacement, facingDirection,
                dodgeCooldownRemaining, IsDodging, dodgeDistance);
            if (movedInDodge && !IsDodging)
            {
                bool continueForward = input.Move.Magnitude > .0001f && HorizontalDot(requestedDirection, dodgeDirection) > .65f;
                planarVelocity = continueForward ? dodgeDirection * Math.Min(settings.MoveSpeed, settings.DodgeSpeed * .55f)
                    : MovementVector3.Zero;
                UpdateState();
            }
            return result;
        }

        public bool CanDodge => dodgeTimeRemaining <= 0f && dodgeCooldownRemaining <= 0f && isGrounded;

        public static float BurstProgress(float fraction, float ease)
        {
            float t = Math.Clamp(fraction, 0f, 1f);
            return t + ease * (t * t * (3f - 2f * t) - t);
        }

        private void UpdatePlanarVelocity(bool moving, MovementVector3 direction, float delta)
        {
            if (!isGrounded && planarVelocity.HorizontalMagnitude > settings.MoveSpeed)
            {
                planarVelocity = MovementMath.NormalizeHorizontal(planarVelocity, facingDirection) * settings.MoveSpeed;
            }

            if (moving)
            {
                if (isGrounded && HorizontalDot(planarVelocity, direction) < -2f)
                {
                    planarVelocity = MoveTowards(planarVelocity, MovementVector3.Zero, settings.Deceleration * delta);
                    facingDirection = direction;
                    return;
                }
                float acceleration = isGrounded ? settings.Acceleration : settings.Acceleration * settings.AirControlFactor;
                planarVelocity = MoveTowards(planarVelocity, direction * settings.MoveSpeed, acceleration * delta);
                facingDirection = direction;
            }
            else if (isGrounded)
            {
                planarVelocity = MoveTowards(planarVelocity, MovementVector3.Zero, settings.Deceleration * delta);
            }
        }

        private static float HorizontalDot(MovementVector3 a, MovementVector3 b) => a.X * b.X + a.Z * b.Z;

        private void UpdateState()
        {
            State = IsDodging ? CharacterMovementState.Dodge
                : !isGrounded ? CharacterMovementState.Airborne
                : planarVelocity.HorizontalMagnitude > 0.01f ? CharacterMovementState.Move
                : CharacterMovementState.Idle;
        }

        private static MovementVector3 MoveTowards(MovementVector3 current, MovementVector3 target, float maxDelta)
        {
            MovementVector3 difference = target - current;
            float distance = difference.HorizontalMagnitude;
            if (distance <= maxDelta)
            {
                return target;
            }

            return current + difference * (maxDelta / distance);
        }
    }
}
