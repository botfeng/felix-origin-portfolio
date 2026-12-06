#nullable enable

using Felix.Core.Movement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityObject = UnityEngine.Object;

namespace Felix.Runtime.Input
{
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerInputAdapter : MonoBehaviour, IPlayerMovementInputSource
    {
        [SerializeField] private InputActionAsset? inputActions;

        private InputActionAsset? instance;
        private InputActionMap? gameplayMap;
        private InputAction? moveAction;
        private InputAction? jumpAction;
        private InputAction? dodgeAction;
        private InputAction? cameraLook;
        private InputAction? cameraZoom;
        private InputAction? releaseCursor;
        private InputAction? captureCursor;
        private InputAction? attackAction, chargeAction;
        internal bool JumpInitiated => IsEnabled && jumpAction!.WasPressedThisFrame();
        internal bool ChargePressed => IsEnabled && chargeAction!.WasPressedThisFrame();
        internal bool ChargeHeld => IsEnabled && chargeAction!.IsPressed();
        internal bool ChargeReleased => IsEnabled && chargeAction!.WasReleasedThisFrame();
        private InputAction? adventureBag, adventureGear, adventurePickup, adventureRespawn;
        internal bool AdventureBagPressed => IsEnabled && adventureBag?.WasPressedThisFrame() == true;
        internal bool AdventureGearPressed => IsEnabled && adventureGear?.WasPressedThisFrame() == true;
        private InputAction? journal, map;
        internal bool FieldJournalPressed => IsEnabled && journal?.WasPressedThisFrame()==true;
        internal bool FieldMapPressed => IsEnabled && map?.WasPressedThisFrame()==true;
        internal bool AdventurePickupPressed => IsEnabled && adventurePickup?.WasPressedThisFrame() == true;
        internal bool AdventureRespawnPressed => IsEnabled && adventureRespawn?.WasPressedThisFrame() == true;

        private InputAction? adventureMount, explorationView;
        internal bool ExplorationViewPressed => IsEnabled && explorationView?.WasPressedThisFrame() == true;
        internal bool AdventureMountPressed => IsEnabled && adventureMount?.WasPressedThisFrame() == true;
        internal bool RidingSprintHeld => IsEnabled && dodgeAction?.IsPressed() == true;

        private readonly InputAction?[] skillActions = new InputAction?[3];
        private int lastMovementReadFrame;
        internal int MenuTransitionFrame { get; set; } = -1;
        internal int InteractionWheelFrame { get; set; } = -1;

        public bool IsEnabled { get; private set; }

        private void OnEnable()
        {
            if (inputActions == null)
            {
                Debug.LogError("Player input actions are not assigned.", this);
                enabled = false;
                return;
            }

            instance = UnityObject.Instantiate(inputActions);
            gameplayMap = instance.FindActionMap("Player", true);
            chargeAction = gameplayMap.FindAction("Charge",true);
            moveAction = gameplayMap.FindAction("Move", true);
            jumpAction = gameplayMap.FindAction("Jump", true);
            dodgeAction = gameplayMap.FindAction("Dodge", true);
            cameraLook = gameplayMap.FindAction("CameraLook", true);
            cameraZoom = gameplayMap.FindAction("CameraZoom", true);
            releaseCursor = gameplayMap.FindAction("ReleaseCursor", true);
            captureCursor = gameplayMap.FindAction("CaptureCursor", true);
            attackAction = gameplayMap.FindAction("Attack", true);
            attackAction.bindingMask = new InputBinding { path = "<Mouse>/leftButton" };
            for (int i = 0; i < skillActions.Length; i++)
            {
                skillActions[i] = gameplayMap.FindAction($"Skill{i + 1}", true);
            }
            adventureBag = gameplayMap.FindAction("AdventureBag", true);
            adventureGear = gameplayMap.FindAction("AdventureGear", true);
            journal = gameplayMap.FindAction("FieldJournal",true);
            map = gameplayMap.FindAction("FieldMap",true);
            adventurePickup = gameplayMap.FindAction("AdventurePickup", true);
            adventureRespawn = gameplayMap.FindAction("AdventureRespawn", true);
            adventureMount = gameplayMap.FindAction("AdventureMount", true);
            explorationView = gameplayMap.FindAction("ExplorationView");
            gameplayMap.Enable();
            lastMovementReadFrame = -1;
            IsEnabled = true;
        }

        private void OnDisable()
        {
            gameplayMap?.Disable();
            gameplayMap?.Dispose();
            gameplayMap = null;
            Destroy(instance);
            instance = null;
            moveAction = null;
            jumpAction = null;
            dodgeAction = null;
            cameraLook = null;
            cameraZoom = null;
            releaseCursor = null;
            captureCursor = null;
            attackAction = null;
            adventureBag = adventureGear = adventurePickup = adventureRespawn = adventureMount = explorationView = null;
            System.Array.Clear(skillActions, 0, skillActions.Length);
            IsEnabled = false;
        }

        public PlayerMovementInput Read()
        {
            if (Time.frameCount == MenuTransitionFrame || !IsEnabled || moveAction == null || jumpAction == null || dodgeAction == null)
            {
                return PlayerMovementInput.None;
            }

            Vector2 move = moveAction.ReadValue<Vector2>();
            bool readEdges = lastMovementReadFrame != Time.frameCount;
            lastMovementReadFrame = Time.frameCount;
            return new PlayerMovementInput(new MovementVector2(move.x, move.y),
                jumpPressed: readEdges && jumpAction.WasPressedThisFrame(),
                dodgePressed: readEdges && dodgeAction.WasPressedThisFrame());
        }

        internal bool TryReadAttackPress(out Vector2 pointerPosition)
        {
            if (IsEnabled && Time.frameCount != MenuTransitionFrame && attackAction!.WasPressedThisFrame() && Mouse.current is { } mouse)
            {
                pointerPosition = mouse.position.ReadValue();
                return true;
            }

            pointerPosition = default;
            return false;
        }

        internal bool TryReadSkillPress(out int slot)
        {
            if (IsEnabled)
            {
                for (int i = 0; i < skillActions.Length; i++)
                {
                    if (skillActions[i]!.WasPressedThisFrame())
                    {
                        slot = i + 1;
                        return true;
                    }
                }
            }
            slot = 0;
            return false;
        }

        internal CameraInputFrame ReadCamera()
        {
            if (!IsEnabled)
            {
                return default;
            }

            float wheel = Time.frameCount == InteractionWheelFrame ? 0f : cameraZoom!.ReadValue<Vector2>().y;
            if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange &&
                Application.platform is RuntimePlatform.WindowsEditor or RuntimePlatform.WindowsPlayer)
            {
                wheel /= 120f;
            }

            bool capture = captureCursor!.WasPressedThisFrame();
            Vector2 pointer = capture && Mouse.current != null ? Mouse.current.position.ReadValue() : default;
            return new CameraInputFrame(cameraLook!.ReadValue<Vector2>(), wheel, releaseCursor!.WasPressedThisFrame(),
                capture, pointer);
        }
    }

    internal readonly struct CameraInputFrame
    {
        public CameraInputFrame(Vector2 lookPixels, float wheelSteps, bool releasePressed, bool capturePressed, Vector2 pointerPosition)
        {
            LookPixels = lookPixels;
            WheelSteps = wheelSteps;
            ReleasePressed = releasePressed;
            CapturePressed = capturePressed;
            PointerPosition = pointerPosition;
        }

        public Vector2 LookPixels { get; }
        public float WheelSteps { get; }
        public bool ReleasePressed { get; }
        public bool CapturePressed { get; }
        public Vector2 PointerPosition { get; }
    }
}
