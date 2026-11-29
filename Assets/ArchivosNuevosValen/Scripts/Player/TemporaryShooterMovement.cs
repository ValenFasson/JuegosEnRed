using UnityEngine;
using UnityEngine.InputSystem;

namespace Shooter.Players
{
    [RequireComponent(typeof(ShooterPlayer), typeof(Rigidbody))]
    public sealed class TemporaryShooterMovement : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float moveSpeed = 5f;
        [SerializeField, Min(0.01f)] private float mouseSensitivity = 0.1f;
        [SerializeField] private bool enableTestElimination;

        private ShooterPlayer avatar;
        private Rigidbody body;

        private Vector2 move;

        private float pitch;
        private float yaw;

        private int lastRound = -1;

        private bool CanMove => avatar.IsInitialized && avatar.CanControl && Cursor.lockState == CursorLockMode.Locked && !Shooter.Flow.ShooterFlowHud.IsLeaveOpen && !Shooter.Chat.RoomTextChat.IsEditing;

        private void Awake()
        {
            avatar = GetComponent<ShooterPlayer>();
            body = GetComponent<Rigidbody>();
        }

        private void Update()
        {
            if (!avatar.IsInitialized || !avatar.IsLocal)
            {
                return;
            }

            CheckRound();

            Keyboard keyboard = Keyboard.current;

            if (keyboard == null || !CanMove)
            {
                ResetInput();

                return;
            }

            if (enableTestElimination && keyboard.kKey.wasPressedThisFrame)
            {
                if (avatar.TryTestElimination())
                {
                    ResetInput();

                    return;
                }
            }

            ReadMovement(keyboard);
            ReadRotation();
        }

        private void FixedUpdate()
        {
            if (!avatar.IsInitialized || !avatar.IsLocal || body.isKinematic)
            {
                ResetInput();

                return;
            }

            if (!CanMove)
            {
                ResetInput();

                body.linearVelocity = new Vector3(0f, body.linearVelocity.y, 0f);
                body.angularVelocity = Vector3.zero;

                return;
            }

            Vector3 direction = body.rotation * new Vector3(move.x, 0f, move.y) * moveSpeed;

            body.linearVelocity = new Vector3(direction.x, body.linearVelocity.y, direction.z);
            body.angularVelocity = Vector3.zero;

            if (yaw != 0f)
            {
                body.MoveRotation(body.rotation * Quaternion.Euler(0f, yaw, 0f));
            }

            yaw = 0f;
        }

        private void CheckRound()
        {
            if (lastRound == avatar.RoundNumber)
            {
                return;
            }

            lastRound = avatar.RoundNumber;

            pitch = 0f;

            ResetInput();
        }

        private void ReadMovement(Keyboard keyboard)
        {
            float horizontal = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float vertical = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);

            move = Vector2.ClampMagnitude(new Vector2(horizontal, vertical), 1f);
        }

        private void ReadRotation()
        {
            if (Mouse.current == null)
            {
                return;
            }

            Vector2 delta = Mouse.current.delta.ReadValue() * mouseSensitivity;

            yaw += delta.x;

            pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);

            avatar.LookPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private void ResetInput()
        {
            move = Vector2.zero;
            yaw = 0f;
        }

        private void OnDisable()
        {
            ResetInput();
        }
    }
}