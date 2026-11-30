using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Hace que el arma en primera persona se sienta "viva":
/// - se atrasa un poquito cuando moves el mouse (sway)
/// - se balancea al caminar y se inclina al moverte de costado
/// - baja y se inclina al deslizarte
/// - rebota al aterrizar
/// - patea para atras al disparar (Kick)
///
/// - se centra al apuntar con click derecho
///
/// Va en el WeaponHolder (hijo de la camara), que tiene adentro las dos manos
/// (WeaponSocket = derecha, LeftWeaponSocket = izquierda). Asi las dos armas
/// de la doble pistola se mueven juntas.
/// </summary>
public class WeaponSway : MonoBehaviour
{
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private CameraEffects cameraEffects;

    [Header("Sway con el mouse")]
    [SerializeField] private float swayPosition = 0.0015f;
    [SerializeField] private float maxSwayPosition = 0.06f;
    [SerializeField] private float swayRotation = 0.08f;
    [SerializeField] private float maxSwayRotation = 6f;
    [SerializeField] private float swaySmooth = 10f;

    [Header("Balanceo al caminar")]
    [SerializeField] private float bobFrequency = 9f;
    [SerializeField] private float bobAmountX = 0.02f;
    [SerializeField] private float bobAmountY = 0.015f;
    [SerializeField] private float strafeTilt = 4f;

    [Header("Slide / aire")]
    [SerializeField] private Vector3 slideOffset = new Vector3(-0.05f, -0.06f, 0f);
    [SerializeField] private float slideTilt = 12f;
    [Tooltip("Cuanto sube/baja el arma segun la velocidad vertical en el aire.")]
    [SerializeField] private float airVerticalFactor = 0.004f;

    [Header("Disparo")]
    [SerializeField] private float kickBack = 0.08f;
    [SerializeField] private float kickUpRotation = 8f;
    [SerializeField] private float cameraKick = 1.2f;
    [SerializeField] private float kickRecoverSpeed = 14f;

    [Header("Apuntar (click derecho)")]
    [Tooltip("Posicion de apuntado por defecto (si el arma no tiene una propia).")]
    [SerializeField] private Vector3 aimPosition = new Vector3(-0.229f, 0.05f, -0.04f);
    [Tooltip("Giro al apuntar, para que el cañon quede derecho.")]
    [SerializeField] private Vector3 aimRotation = new Vector3(0f, 5f, 0f);
    [Tooltip("Que tan rapido entra y sale del apuntado (1 / segundos).")]
    [SerializeField] private float aimSpeed = 8f;
    [Tooltip("Apuntando, el sway y el balanceo se multiplican por esto.")]
    [SerializeField] private float aimSwayMultiplier = 0.2f;

    private PlayerWeaponController weapon;
    private Vector3 restPosition;
    private Quaternion restRotation;

    private Vector3 swayOffset;
    private Vector3 swayEuler;
    private Vector3 moveOffset;
    private Vector3 moveEuler;
    private float bobTimer;
    private float kickAmount;
    private float aimAmount; // 0 = sin apuntar, 1 = apuntando del todo

    private void Awake()
    {
        restPosition = transform.localPosition;
        restRotation = transform.localRotation;

        if (movement == null)
            movement = GetComponentInParent<PlayerMovement>();

        if (cameraEffects == null)
            cameraEffects = GetComponentInParent<CameraEffects>();

        weapon = GetComponentInParent<PlayerWeaponController>();
    }

    private void UpdateAim(float dt)
    {
        float target = 0f;
        if (weapon != null && weapon.IsAiming)
            target = 1f;

        aimAmount = Mathf.MoveTowards(aimAmount, target, aimSpeed * dt);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;

        UpdateAim(dt);
        UpdateMouseSway(dt);
        UpdateMovementSway(dt);

        kickAmount = Mathf.Lerp(kickAmount, 0f, kickRecoverSpeed * dt);

        // Apuntando el arma se mueve mucho menos (si no, no podes apuntar).
        float swayMultiplier = Mathf.Lerp(1f, aimSwayMultiplier, aimAmount);

        // Los offsets estan en el espacio de la camara (el padre de este objeto).
        Vector3 kickOffset = new Vector3(0f, 0f, -kickBack * kickAmount);
        Vector3 kickEuler = new Vector3(-kickUpRotation * kickAmount * swayMultiplier, 0f, 0f);

        // Cada arma dice donde tiene que quedar al apuntar (GunDefinition.AimPosition).
        Vector3 currentAimPosition = aimPosition;
        if (weapon != null && weapon.CurrentGun != null)
            currentAimPosition = weapon.CurrentGun.AimPosition;

        Vector3 position = restPosition + currentAimPosition * aimAmount;
        position += (swayOffset + moveOffset) * swayMultiplier + kickOffset;

        Vector3 euler = aimRotation * aimAmount;
        euler += (swayEuler + moveEuler) * swayMultiplier + kickEuler;

        transform.localPosition = position;
        transform.localRotation = Quaternion.Euler(euler) * restRotation;
    }

    /// <summary>
    /// Lo llama el arma cada vez que dispara. cameraDegrees = cuanto patea la camara
    /// (si es 0 usa el valor por defecto cameraKick).
    /// </summary>
    public void Kick(float cameraDegrees)
    {
        kickAmount = 1f;

        if (cameraDegrees <= 0f)
            cameraDegrees = cameraKick;

        if (cameraEffects != null)
            cameraEffects.Kick(cameraDegrees);
    }


    private void UpdateMouseSway(float dt)
    {
        Vector2 mouseDelta = Vector2.zero;
        Mouse mouse = Mouse.current;
        if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            mouseDelta = mouse.delta.ReadValue();

        // El arma se queda "atras" del movimiento del mouse.
        Vector3 targetOffset = new Vector3(-mouseDelta.x, -mouseDelta.y, 0f) * swayPosition;
        targetOffset = Vector3.ClampMagnitude(targetOffset, maxSwayPosition);

        float pitch = Mathf.Clamp(mouseDelta.y * swayRotation, -maxSwayRotation, maxSwayRotation);
        // Invertido porque el mouse sube = mira para arriba, pero el arma baja.
        float yaw = Mathf.Clamp(-mouseDelta.x * swayRotation, -maxSwayRotation, maxSwayRotation);
        // Invertido porque el mouse derecha = mira para la derecha, pero el arma se queda atras.
        float roll = Mathf.Clamp(-mouseDelta.x * swayRotation, -maxSwayRotation, maxSwayRotation);
        Vector3 targetEuler = new Vector3(pitch, yaw, roll);

        swayOffset = Vector3.Lerp(swayOffset, targetOffset, swaySmooth * dt);
        swayEuler = Vector3.Lerp(swayEuler, targetEuler, swaySmooth * dt);
    }

    private void UpdateMovementSway(float dt)
    {
        if (movement == null)
            return;

        Vector3 velocity = movement.Velocity;
        float flatSpeed = new Vector3(velocity.x, 0f, velocity.z).magnitude;

        Vector3 targetOffset = Vector3.zero;
        Vector3 targetEuler = Vector3.zero;

        // Inclinarse al moverse de costado.
        targetEuler.z = -movement.MoveInput.x * strafeTilt;

        if (movement.IsSliding)
        {
            targetOffset += slideOffset;
            targetEuler.z += slideTilt;
        }
        else if (movement.IsGrounded && flatSpeed > 1f)
        {
            // Balanceo en forma de "8" al caminar.
            bobTimer += dt * bobFrequency * (flatSpeed / movement.SprintSpeed);
            targetOffset.x += Mathf.Cos(bobTimer) * bobAmountX;
            targetOffset.y += Mathf.Abs(Mathf.Sin(bobTimer)) * bobAmountY;
        }

        if (!movement.IsGrounded)
        {
            // En el aire el arma sube cuando caes y baja cuando subis.
            targetOffset.y += Mathf.Clamp(-velocity.y * airVerticalFactor, -0.05f, 0.05f);
        }

        moveOffset = Vector3.Lerp(moveOffset, targetOffset, 8f * dt);
        moveEuler = Vector3.Lerp(moveEuler, targetEuler, 8f * dt);
    }
}
