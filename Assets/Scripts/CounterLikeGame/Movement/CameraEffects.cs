using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// "Feel" de la camara. Va en la camara, que tiene que ser hija del CameraPivot
/// (el pivot gira con el mouse, esta camara solo suma efectos encima):
/// - inclinacion al moverte de costado, al girar rapido y en el wall run
/// - FOV que se abre con la velocidad
/// - balanceo al caminar (head bob)
/// - "golpe" al aterrizar
/// - patada al disparar (la llama WeaponSway)
/// Solo afecta al jugador local (la camara de los demas esta apagada).
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraEffects : MonoBehaviour
{
    [SerializeField] private PlayerMovement movement;

    [Header("Inclinacion (roll)")]
    [SerializeField] private float strafeTilt = 1.5f;
    [Tooltip("Inclinacion extra al girar rapido con el mouse.")]
    [SerializeField] private float mouseTilt = 0.08f;
    [SerializeField] private float maxMouseTilt = 3f;
    [SerializeField] private float wallRunTilt = 12f;
    [SerializeField] private float slideTilt = 3f;
    [SerializeField] private float tiltSpeed = 10f;

    [Header("FOV")]
    [SerializeField] private float baseFov = 90f;
    [Tooltip("Grados de FOV que se suman yendo a maxima velocidad.")]
    [SerializeField] private float speedFovBonus = 10f;
    [SerializeField] private float fovSpeedForMax = 13f;
    [SerializeField] private float fovChangeSpeed = 6f;
    [Tooltip("Al apuntar el FOV se multiplica por esto (zoom).")]
    [SerializeField] private float aimFovMultiplier = 0.8f;
    [SerializeField] private float aimFovChangeSpeed = 14f;

    [Header("Balanceo al caminar")]
    [SerializeField] private float bobFrequency = 9f;
    [SerializeField] private float bobAmountY = 0.04f;
    [SerializeField] private float bobAmountX = 0.025f;

    [Header("Aterrizaje")]
    [SerializeField] private float landingDipPerSpeed = 0.025f;
    [SerializeField] private float maxLandingDip = 0.35f;
    [SerializeField] private float landingRecoverSpeed = 8f;

    [Header("Patada al disparar")]
    [SerializeField] private float kickRecoverSpeed = 12f;

    private Camera cam;
    private PlayerWeaponController weapon;
    private Vector3 startLocalPosition;

    private float currentRoll;
    private float bobTimer;
    private Vector3 currentBob;
    private float landingDip;
    private float kickPitch;

    private bool wasGrounded = true;
    private float lastVerticalSpeed;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        startLocalPosition = transform.localPosition;

        if (movement == null)
            movement = GetComponentInParent<PlayerMovement>();

        weapon = GetComponentInParent<PlayerWeaponController>();
    }

    private void LateUpdate()
    {
        if (movement == null || !cam.enabled)
            return;

        float dt = Time.deltaTime;

        UpdateRoll(dt);
        UpdateFov(dt);
        UpdateBob(dt);
        UpdateLanding(dt);

        kickPitch = Mathf.Lerp(kickPitch, 0f, kickRecoverSpeed * dt);

        transform.localPosition = startLocalPosition + currentBob + Vector3.down * landingDip;
        transform.localRotation = Quaternion.Euler(-kickPitch, 0f, currentRoll);
    }

    /// <summary>Patada hacia arriba de la camara, en grados. La llama el arma al disparar.</summary>
    public void Kick(float degrees)
    {
        kickPitch += degrees;
    }

    private void UpdateRoll(float dt)
    {
        float targetRoll = -movement.MoveInput.x * strafeTilt;

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            float mouseRoll = -mouse.delta.ReadValue().x * mouseTilt;
            targetRoll += Mathf.Clamp(mouseRoll, -maxMouseTilt, maxMouseTilt);
        }

        if (movement.IsWallRunning)
            targetRoll = movement.WallRunSide * wallRunTilt;
        else if (movement.IsSliding)
            targetRoll += slideTilt;

        currentRoll = Mathf.Lerp(currentRoll, targetRoll, tiltSpeed * dt);
    }

    private void UpdateFov(float dt)
    {
        Vector3 velocity = movement.Velocity;
        float flatSpeed = new Vector3(velocity.x, 0f, velocity.z).magnitude;

        // Por debajo de la velocidad de caminar no cambia nada.
        float extraSpeed = flatSpeed - movement.WalkSpeed;
        float maxExtra = fovSpeedForMax - movement.WalkSpeed;
        float percent = Mathf.Clamp01(extraSpeed / maxExtra);

        float targetFov = baseFov + speedFovBonus * percent;
        float changeSpeed = fovChangeSpeed;

        if (weapon != null && weapon.IsAiming)
        {
            // Cada arma tiene su zoom (el sniper hace mas zoom que la pistola).
            if (weapon.CurrentGun != null)
                targetFov *= weapon.CurrentGun.AimFovMultiplier;
            else
                targetFov *= aimFovMultiplier;
            changeSpeed = aimFovChangeSpeed; // el zoom de apuntar es mas rapido
        }

        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, changeSpeed * dt);
    }

    private void UpdateBob(float dt)
    {
        Vector3 velocity = movement.Velocity;
        float flatSpeed = new Vector3(velocity.x, 0f, velocity.z).magnitude;

        bool walking = movement.IsGrounded && !movement.IsSliding && flatSpeed > 1f;

        Vector3 targetBob = Vector3.zero;
        if (walking)
        {
            float speedPercent = flatSpeed / movement.WalkSpeed;
            bobTimer += dt * bobFrequency * speedPercent;

            targetBob.y = Mathf.Sin(bobTimer * 2f) * bobAmountY;
            targetBob.x = Mathf.Cos(bobTimer) * bobAmountX;
        }

        currentBob = Vector3.Lerp(currentBob, targetBob, 10f * dt);
    }

    private void UpdateLanding(float dt)
    {
        if (movement.IsGrounded && !wasGrounded)
        {
            float fallSpeed = -lastVerticalSpeed;
            if (fallSpeed > 3f)
                landingDip = Mathf.Min(landingDip + fallSpeed * landingDipPerSpeed, maxLandingDip);
        }

        wasGrounded = movement.IsGrounded;
        lastVerticalSpeed = movement.Velocity.y;

        landingDip = Mathf.Lerp(landingDip, 0f, landingRecoverSpeed * dt);
    }
}
