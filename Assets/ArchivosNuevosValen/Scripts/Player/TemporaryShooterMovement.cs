using UnityEngine;
using UnityEngine.InputSystem;

namespace Shooter.Players
{
    // Test-only movement. Replace with the team's final controller, retaining ShooterPlayer.
    [RequireComponent(typeof(ShooterPlayer), typeof(Rigidbody))]
    public sealed class TemporaryShooterMovement : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float moveSpeed = 5f;
        [SerializeField, Min(0.01f)] private float mouseSensitivity = 0.1f;
        [SerializeField] private bool enableTestElimination;
        private ShooterPlayer avatar;
        private Rigidbody body;
        private Vector2 move;
        private float pitch, yaw;
        private int lastRound = -1;

        private void Awake() { avatar = GetComponent<ShooterPlayer>(); body = GetComponent<Rigidbody>(); }

        private void Update()
        {
            if (!avatar.IsLocal) return;
            if (lastRound != avatar.RoundNumber) { lastRound = avatar.RoundNumber; pitch = yaw = 0; }
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !avatar.CanControl || Cursor.lockState != CursorLockMode.Locked)
            { move = Vector2.zero; yaw = 0; return; }
            if (enableTestElimination && keyboard.kKey.wasPressedThisFrame)
            { avatar.TryTestElimination(); return; }
            move = Vector2.ClampMagnitude(new Vector2((keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0)), 1);
            if (Mouse.current == null) return;
            Vector2 delta = Mouse.current.delta.ReadValue() * mouseSensitivity;
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, -85, 85);
            avatar.LookPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
        }

        private void FixedUpdate()
        {
            if (!avatar.IsLocal || body.isKinematic) return;
            bool active = avatar.CanControl && Cursor.lockState == CursorLockMode.Locked;
            Vector3 direction = active ? body.rotation * new Vector3(move.x, 0, move.y) * moveSpeed : Vector3.zero;
            body.linearVelocity = new Vector3(direction.x, body.linearVelocity.y, direction.z);
            body.angularVelocity = Vector3.zero;
            if (active && yaw != 0) body.MoveRotation(body.rotation * Quaternion.Euler(0, yaw, 0));
            yaw = 0;
        }
    }
}
