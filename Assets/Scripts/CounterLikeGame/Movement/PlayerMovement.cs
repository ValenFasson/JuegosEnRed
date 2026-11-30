using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Movimiento en primera persona rapido y liviano:
/// caminar, esprintar (Shift), saltar (con bunny hop que NO acumula velocidad), agacharse,
/// deslizarse (slide), salto en pared (wall jump) y correr por la pared (wall run).
///
/// Usa un CharacterController en vez de un Rigidbody: todo se calcula a mano en Update,
/// asi la camara se mueve igual de suave que los FPS de la pantalla.
///
/// Online (Photon): solo el dueño del jugador lee el teclado y se mueve.
/// La posicion y rotacion las sincroniza el PhotonTransformView que ya tiene el prefab.
/// Este script solo manda por red "cuanto esta agachado" para que los demas
/// vean (y le peguen) al jugador agachado.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PhotonView))]
public class PlayerMovement : MonoBehaviourPun, IPunObservable
{
    [Header("Referencias")]
    [Tooltip("Objeto que gira arriba/abajo con el mouse. La camara va adentro.")]
    [SerializeField] private Transform cameraPivot;
    [Tooltip("El cuerpo del jugador (skin + hitbox de la cabeza). Se inclina con Q / E.")]
    [SerializeField] private Transform model;

    [Header("Mouse")]
    [SerializeField] private float mouseSensitivity = 0.1f;

    [Header("Inclinarse (Q / E)")]
    [Tooltip("Cuanto se corre la camara al costado.")]
    [SerializeField] private float leanDistance = 0.45f;
    [Tooltip("Cuanto se inclina la camara (grados).")]
    [SerializeField] private float leanCameraAngle = 12f;
    [Tooltip("Cuanto se inclina el cuerpo que ven los demas (grados).")]
    [SerializeField] private float leanModelAngle = 15f;
    [SerializeField] private float leanSpeed = 7f;

    [Header("Caminar")]
    [SerializeField] private float walkSpeed = 5f;
    [Tooltip("Velocidad manteniendo Shift.")]
    [SerializeField] private float sprintSpeed = 8f;
    [SerializeField] private float crouchSpeed = 4f;
    [Tooltip("Que tan rapido llega a la velocidad maxima en el piso. Alto = respuesta instantanea.")]
    [SerializeField] private float groundAcceleration = 80f;

    [Header("Aire")]
    [Tooltip("Que tan rapido podes cambiar de direccion en el aire.")]
    [SerializeField] private float airAcceleration = 25f;
    [Tooltip("Velocidad horizontal maxima en el aire. Es el techo absoluto, nunca se pasa.")]
    [SerializeField] private float maxAirSpeed = 13f;

    [Header("Salto")]
    [SerializeField] private float jumpHeight = 1.3f;
    [SerializeField] private float gravity = 25f;
    [Tooltip("Tiempo extra para saltar despues de salir de un borde.")]
    [SerializeField] private float coyoteTime = 0.1f;
    [Tooltip("Si apretas salto un poquito antes de tocar el piso, igual salta.")]
    [SerializeField] private float jumpBufferTime = 0.15f;

    [Header("Bunny hop (no acumulativo)")]
    [Tooltip("Velocidad que suma cada salto desde el piso.")]
    [SerializeField] private float bhopBoost = 1f;
    [Tooltip("El bunny hop nunca pasa esta velocidad, por mas saltos que encadenes.")]
    [SerializeField] private float maxBhopSpeed = 10f;

    [Header("Agacharse")]
    [SerializeField] private float standHeight = 2f;
    [SerializeField] private float crouchHeight = 1.2f;
    [SerializeField] private float crouchTransitionSpeed = 8f;

    [Header("Slide")]
    [Tooltip("Velocidad minima para que al agacharte corriendo hagas slide.")]
    [SerializeField] private float slideMinSpeed = 6.5f;
    [SerializeField] private float slideBoost = 4f;
    [SerializeField] private float maxSlideSpeed = 13f;
    [Tooltip("Cuanto frena el slide por segundo.")]
    [SerializeField] private float slideFriction = 7f;
    [SerializeField] private float slideCooldown = 0.6f;

    [Header("Paredes")]
    [SerializeField] private LayerMask wallMask = ~0;
    [Tooltip("Distancia extra (ademas del radio) para detectar una pared.")]
    [SerializeField] private float wallCheckDistance = 0.5f;
    [SerializeField] private float wallJumpUpSpeed = 7.5f;
    [SerializeField] private float wallJumpPushSpeed = 6f;
    [Tooltip("Saltos en pared permitidos antes de volver a tocar el piso.")]
    [SerializeField] private int maxWallJumps = 2;

    [Header("Wall run")]
    [SerializeField] private float wallRunMinSpeed = 4.5f;
    [SerializeField] private float wallRunMaxTime = 1.2f;
    [Tooltip("Gravedad mientras corres por la pared (mucho menor que la normal).")]
    [SerializeField] private float wallRunGravity = 5f;
    [Tooltip("Altura minima sobre el piso para empezar un wall run.")]
    [SerializeField] private float wallRunMinHeight = 1f;

    // ---------- Componentes ----------
    private CharacterController controller;
    private PlayerHealth health;
    private NetworkPlayerStats stats;
    private Shooter.Players.ShooterPlayer avatar;
    private Collider[] ownColliders;
    private PlayerWeaponController weapon;

    // ---------- Input ----------
    private Vector2 moveInput;
    private bool crouchHeld;
    private bool sprintHeld;
    private float leanInput;
    private bool jumpPressedThisFrame;
    private float jumpBufferTimer;

    // ---------- Estado ----------
    private Vector3 velocity;
    private float pitch;
    private bool isGrounded;
    private float coyoteTimer;
    private bool isSliding;
    private float slideCooldownTimer;
    private bool isWallRunning;
    private Vector3 wallRunNormal;
    private float wallRunTimer;
    private float wallRunLockTimer;
    private int wallJumpsLeft;

    // Contadores de saltos: cada vez que cambian, PlayerSounds sabe que tiene que sonar
    // un salto. Se mandan por red asi los demas tambien lo escuchan.
    private int jumpCount;
    private int wallJumpCount;

    // Agachado: 0 = parado, 1 = agachado del todo.
    private float crouchAmount;
    private float networkCrouchAmount;
    private float cameraStandHeight;

    // Inclinacion: -1 = izquierda, 0 = derecho, 1 = derecha.
    private float leanAmount;
    private float networkLeanAmount;

    // De que lado esta la pared del wall run (llega por red, para la animacion).
    private float networkWallRunSide;

    // ---------- Datos publicos (los leen CameraEffects y WeaponSway) ----------
    public Vector3 Velocity { get { return velocity; } }
    public Vector2 MoveInput { get { return moveInput; } }
    public bool IsGrounded { get { return isGrounded; } }
    public bool IsSliding { get { return isSliding; } }
    public bool IsWallRunning { get { return isWallRunning; } }
    public float CrouchAmount { get { return crouchAmount; } }
    public float WalkSpeed { get { return walkSpeed * (stats != null ? stats.SpeedMultiplier : 1f); } }
    public float SprintSpeed { get { return sprintSpeed * (stats != null ? stats.SpeedMultiplier : 1f); } }
    public int JumpCount { get { return jumpCount; } }
    public int WallJumpCount { get { return wallJumpCount; } }
    public Transform CameraPivot { get { return cameraPivot; } }
    public bool IsLocal { get { return IsLocalPlayer; } }

    /// <summary>-1 si la pared del wall run esta a la izquierda, 1 si esta a la derecha.</summary>
    public float WallRunSide
    {
        get
        {
            if (!isWallRunning)
                return 0f;

            if (!IsLocalPlayer)
                return networkWallRunSide;

            if (Vector3.Dot(wallRunNormal, transform.right) > 0f)
                return -1f;

            return 1f;
        }
    }

    private bool IsLocalPlayer
    {
        get { return !PhotonNetwork.InRoom || photonView.IsMine; }
    }

    public void ResetAt(Pose pose)
    {
        bool wasEnabled = controller.enabled;
        controller.enabled = false;
        transform.SetPositionAndRotation(pose.position, pose.rotation);
        velocity = Vector3.zero;
        moveInput = Vector2.zero;
        pitch = crouchAmount = networkCrouchAmount = leanAmount = networkLeanAmount = 0f;
        jumpBufferTimer = coyoteTimer = slideCooldownTimer = wallRunTimer = wallRunLockTimer = 0f;
        isSliding = isWallRunning = jumpPressedThisFrame = crouchHeld = false;
        wallJumpsLeft = maxWallJumps;
        if (cameraPivot != null) cameraPivot.localRotation = Quaternion.identity;
        ApplyCrouchShape();
        ApplyLean();
        controller.enabled = wasEnabled;
        if (wasEnabled) IgnoreOwnColliders();
    }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        health = GetComponent<PlayerHealth>();
        stats = GetComponent<NetworkPlayerStats>();
        avatar = GetComponent<Shooter.Players.ShooterPlayer>();
        weapon = GetComponent<PlayerWeaponController>();

        if (cameraPivot != null)
            cameraStandHeight = cameraPivot.localPosition.y;

        // El CharacterController no tiene que chocar con los colliders de su propio
        // cuerpo (por ejemplo la cabeza, que se usa para los headshots).
        ownColliders = GetComponentsInChildren<Collider>(true);
        IgnoreOwnColliders();
    }

    public void IgnoreOwnColliders()
    {
        if (controller == null || ownColliders == null) return;
        for (int i = 0; i < ownColliders.Length; i++)
        {
            if (ownColliders[i] != null && ownColliders[i] != controller)
                Physics.IgnoreCollision(controller, ownColliders[i]);
        }
    }

    private void Start()
    {
        wallJumpsLeft = maxWallJumps;
        if (avatar != null) return; // ShooterPlayer administra cámara, listener y disponibilidad de la ronda.

        // Solo el jugador local usa su camara y su "oido" (AudioListener).
        // Si no, cada jugador veria por la camara de otro.
        Camera playerCamera = GetComponentInChildren<Camera>(true);
        if (playerCamera != null)
        {
            playerCamera.enabled = IsLocalPlayer;

            AudioListener listener = playerCamera.GetComponent<AudioListener>();
            if (listener != null)
                listener.enabled = IsLocalPlayer;
        }

        if (!IsLocalPlayer)
            return;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        // Los jugadores de los otros solo copian el agachado que llega por red.
        if (!IsLocalPlayer)
        {
            crouchAmount = Mathf.MoveTowards(crouchAmount, networkCrouchAmount, crouchTransitionSpeed * Time.deltaTime);
            ApplyCrouchShape();

            leanAmount = Mathf.MoveTowards(leanAmount, networkLeanAmount, leanSpeed * Time.deltaTime);
            ApplyLean();
            return;
        }

        if (!controller.enabled || (health != null && health.IsDead) ||
            (avatar != null && (!avatar.CanControl || Shooter.Flow.ShooterFlowHud.IsLeaveOpen ||
                Shooter.Chat.RoomTextChat.IsEditing || Cursor.lockState != CursorLockMode.Locked)))
        {
            velocity = Vector3.zero;
            moveInput = Vector2.zero;
            jumpPressedThisFrame = false;
            return;
        }

        float dt = Time.deltaTime;

        ReadInput();
        UpdateLean(dt);
        Look();
        UpdateTimers(dt);
        UpdateCrouch(dt);

        if (isGrounded)
            GroundMove(dt);
        else
            AirMove(dt);

        TryJump();
        ApplyGravity(dt);

        controller.Move(velocity * dt);
        AfterMove();
    }

    // =====================================================================
    // Input
    // =====================================================================

    private void ReadInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            moveInput = Vector2.zero;
            crouchHeld = false;
            sprintHeld = false;
            return;
        }

        float horizontal = 0f;
        float vertical = 0f;

        if (keyboard.wKey.isPressed) vertical += 1f;
        if (keyboard.sKey.isPressed) vertical -= 1f;
        if (keyboard.dKey.isPressed) horizontal += 1f;
        if (keyboard.aKey.isPressed) horizontal -= 1f;

        moveInput = Vector2.ClampMagnitude(new Vector2(horizontal, vertical), 1f);

        crouchHeld = keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed;
        sprintHeld = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

        leanInput = 0f;
        if (keyboard.qKey.isPressed) leanInput -= 1f;
        if (keyboard.eKey.isPressed) leanInput += 1f;

        // Si mantenes la barra tambien cuenta: asi se puede hacer bhop manteniendo.
        if (keyboard.spaceKey.isPressed)
            jumpBufferTimer = jumpBufferTime;

        // Los saltos en pared piden apretar de nuevo (si no, mantener la barra
        // gastaria todos los wall jumps de una).
        jumpPressedThisFrame = keyboard.spaceKey.wasPressedThisFrame;
    }

    private void Look()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
            return;

        // Apuntando, la sensibilidad baja igual que el zoom (asi el sniper no se siente rapidisimo).
        float sensitivity = mouseSensitivity;
        if (IsAiming() && weapon.CurrentGun != null)
            sensitivity *= weapon.CurrentGun.AimFovMultiplier;

        Vector2 delta = mouse.delta.ReadValue() * sensitivity;

        // Girar el cuerpo a los costados (en Update, para que sea suave).
        transform.Rotate(0f, delta.x, 0f);

        // Mirar arriba/abajo solo con el pivot de la camara.
        pitch -= delta.y;
        pitch = Mathf.Clamp(pitch, -89f, 89f);

        if (cameraPivot != null)
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, -leanAmount * leanCameraAngle);
    }

    // =====================================================================
    // Inclinarse (Q / E)
    // =====================================================================

    private void UpdateLean(float dt)
    {
        leanAmount = Mathf.MoveTowards(leanAmount, leanInput, leanSpeed * dt);
        ApplyLean();
    }

    /// <summary>Mueve la camara al costado e inclina el cuerpo segun leanAmount (-1 izquierda, 1 derecha).</summary>
    private void ApplyLean()
    {
        // El cuerpo se inclina desde los pies (asi la cabeza, que es hitbox, tambien se corre).
        if (model != null)
            model.localRotation = Quaternion.Euler(0f, 0f, -leanAmount * leanModelAngle);

        if (cameraPivot != null && IsLocalPlayer)
        {
            Vector3 cameraPosition = cameraPivot.localPosition;
            cameraPosition.x = leanAmount * leanDistance;
            cameraPivot.localPosition = cameraPosition;
        }
    }

    private void UpdateTimers(float dt)
    {
        jumpBufferTimer -= dt;
        slideCooldownTimer -= dt;
        wallRunLockTimer -= dt;

        if (isGrounded)
            coyoteTimer = coyoteTime;
        else
            coyoteTimer -= dt;
    }

    // =====================================================================
    // Agacharse y slide
    // =====================================================================

    private void UpdateCrouch(float dt)
    {
        bool wantsCrouch = crouchHeld;

        // Si hay techo arriba no te podes parar.
        if (!wantsCrouch && crouchAmount > 0f && IsCeilingAbove())
            wantsCrouch = true;

        // Empezar un slide: agacharse en el piso yendo rapido.
        if (crouchHeld && !isSliding && isGrounded && slideCooldownTimer <= 0f)
        {
            Vector3 flatVelocity = GetFlatVelocity();
            if (flatVelocity.magnitude >= slideMinSpeed)
                StartSlide(flatVelocity);
        }

        // El slide termina al soltar agacharse.
        if (isSliding && !crouchHeld)
            isSliding = false;

        float target = wantsCrouch ? 1f : 0f;
        crouchAmount = Mathf.MoveTowards(crouchAmount, target, crouchTransitionSpeed * dt);
        ApplyCrouchShape();
    }

    private void StartSlide(Vector3 flatVelocity)
    {
        isSliding = true;
        slideCooldownTimer = slideCooldown;

        float newSpeed = Mathf.Min(flatVelocity.magnitude + slideBoost, maxSlideSpeed);
        Vector3 newFlat = flatVelocity.normalized * newSpeed;
        velocity = new Vector3(newFlat.x, velocity.y, newFlat.z);
    }

    /// <summary>Ajusta la altura del collider y de la camara segun crouchAmount (el cuerpo lo agacha la animacion).</summary>
    private void ApplyCrouchShape()
    {
        float height = Mathf.Lerp(standHeight, crouchHeight, crouchAmount);
        float heightLost = standHeight - height;

        // El pivot del jugador esta en los pies: el collider crece desde abajo.
        controller.height = height;
        controller.center = new Vector3(0f, height * 0.5f, 0f);

        if (cameraPivot != null && IsLocalPlayer)
        {
            Vector3 cameraPosition = cameraPivot.localPosition;
            cameraPosition.y = cameraStandHeight - heightLost;
            cameraPivot.localPosition = cameraPosition;
        }
    }

    private bool IsCeilingAbove()
    {
        Vector3 top = transform.position + Vector3.up * (controller.height - controller.radius);
        float distance = (standHeight - controller.height) + 0.1f;
        RaycastHit hit;
        return SphereCastIgnoringSelf(top, Vector3.up, controller.radius * 0.9f, distance, out hit);
    }

    // =====================================================================
    // Movimiento en el piso
    // =====================================================================

    private void GroundMove(float dt)
    {
        Vector3 flatVelocity = GetFlatVelocity();

        if (isSliding)
        {
            // En el slide no manejas la direccion: solo vas frenando de a poco.
            flatVelocity = Vector3.MoveTowards(flatVelocity, Vector3.zero, slideFriction * dt);

            if (flatVelocity.magnitude < crouchSpeed)
                isSliding = false;
        }
        else
        {
            float speedMultiplier = stats != null ? stats.SpeedMultiplier : 1f;
            float targetSpeed = Mathf.Lerp(GetMoveSpeed(), crouchSpeed, crouchAmount) * speedMultiplier;

            // Apuntando caminas mas lento (cada arma dice cuanto).
            if (IsAiming())
                targetSpeed *= weapon.AimMovementMultiplier;

            Vector3 wishVelocity = GetWishDirection() * targetSpeed;
            flatVelocity = Vector3.MoveTowards(flatVelocity, wishVelocity, groundAcceleration * dt);
        }

        velocity.x = flatVelocity.x;
        velocity.z = flatVelocity.z;
    }

    // =====================================================================
    // Movimiento en el aire y wall run
    // =====================================================================

    private void AirMove(float dt)
    {
        UpdateWallRun();

        Vector3 flatVelocity = GetFlatVelocity();

        if (isWallRunning)
        {
            // Correr pegado a la pared, en la direccion en la que estas mirando.
            Vector3 alongWall = Vector3.Cross(wallRunNormal, Vector3.up);
            if (Vector3.Dot(alongWall, transform.forward) < 0f)
                alongWall = -alongWall;

            float speedMultiplier = stats != null ? stats.SpeedMultiplier : 1f;
            float speed = Mathf.Min(Mathf.Max(flatVelocity.magnitude, SprintSpeed), maxAirSpeed * speedMultiplier);
            flatVelocity = alongWall * speed;

            // Un empujoncito hacia la pared para no despegarse.
            flatVelocity -= wallRunNormal * 1f;
        }
        else
        {
            Vector3 wishDirection = GetWishDirection();

            if (wishDirection.sqrMagnitude > 0.01f)
            {
                // En el aire podes redirigir la velocidad que ya tenes, pero no ganar de mas.
                float currentSpeed = flatVelocity.magnitude;
                float speedMultiplier = stats != null ? stats.SpeedMultiplier : 1f;
                float targetSpeed = Mathf.Max(currentSpeed, GetMoveSpeed() * speedMultiplier);
                Vector3 wishVelocity = wishDirection * targetSpeed;
                flatVelocity = Vector3.MoveTowards(flatVelocity, wishVelocity, airAcceleration * dt);
            }

            // Techo de velocidad: esto es lo que evita que el juego se vuelva un caos.
            flatVelocity = Vector3.ClampMagnitude(flatVelocity, maxAirSpeed * (stats != null ? stats.SpeedMultiplier : 1f));
        }

        velocity.x = flatVelocity.x;
        velocity.z = flatVelocity.z;
    }

    private void UpdateWallRun()
    {
        RaycastHit wallHit;
        bool hasSideWall = FindSideWall(out wallHit);

        bool canWallRun =
            hasSideWall &&
            moveInput.y > 0f &&
            wallRunLockTimer <= 0f &&
            wallRunTimer < wallRunMaxTime &&
            GetFlatVelocity().magnitude >= wallRunMinSpeed &&
            !IsNearGround(wallRunMinHeight);

        if (canWallRun)
        {
            if (!isWallRunning)
            {
                // Al engancharse a la pared se corta la caida.
                if (velocity.y < 0f)
                    velocity.y = 0f;
            }

            isWallRunning = true;
            wallRunNormal = wallHit.normal;
            wallRunTimer += Time.deltaTime;
        }
        else
        {
            isWallRunning = false;
        }
    }

    // =====================================================================
    // Saltos
    // =====================================================================

    private void TryJump()
    {
        if (jumpBufferTimer <= 0f)
            return;

        // 1) Salto normal desde el piso (o justo despues de salir de un borde).
        if (coyoteTimer > 0f)
        {
            GroundJump();
            return;
        }

        if (!jumpPressedThisFrame)
            return;

        // 2) Salto desde el wall run.
        if (isWallRunning)
        {
            WallJump(wallRunNormal);
            return;
        }

        // 3) Wall jump: en el aire, cerca de cualquier pared.
        if (wallJumpsLeft > 0)
        {
            RaycastHit wallHit;
            if (FindAnyWall(out wallHit))
                WallJump(wallHit.normal);
        }
    }

    private void GroundJump()
    {
        Vector3 flatVelocity = GetFlatVelocity();
        float speed = flatVelocity.magnitude;

        // Bunny hop NO acumulativo:
        // cada salto suma un poquito, pero nunca se pasa de maxBhopSpeed.
        // Si venis de un slide (mas rapido) mantenes esa velocidad en ESTE salto,
        // pero el proximo bhop ya te vuelve a limitar.
        bool isPressingMove = GetWishDirection().sqrMagnitude > 0.01f;

        float newSpeed;
        if (isSliding)
            newSpeed = speed;
        else if (speed > maxBhopSpeed)
            newSpeed = maxBhopSpeed;
        else if (isPressingMove)
            newSpeed = Mathf.Min(speed + bhopBoost, maxBhopSpeed);
        else
            newSpeed = speed;

        if (speed > 0.1f)
            flatVelocity = flatVelocity.normalized * newSpeed;

        velocity.x = flatVelocity.x;
        velocity.z = flatVelocity.z;
        velocity.y = Mathf.Sqrt(2f * gravity * jumpHeight);

        isSliding = false;
        isGrounded = false;
        coyoteTimer = 0f;
        jumpBufferTimer = 0f;
        jumpCount++;
    }

    private void WallJump(Vector3 wallNormal)
    {
        Vector3 flatVelocity = GetFlatVelocity();
        flatVelocity += wallNormal * wallJumpPushSpeed;
        flatVelocity = Vector3.ClampMagnitude(flatVelocity, maxAirSpeed);

        velocity.x = flatVelocity.x;
        velocity.z = flatVelocity.z;
        velocity.y = wallJumpUpSpeed;

        wallJumpsLeft--;
        isWallRunning = false;
        wallRunLockTimer = 0.3f; // para no re-engancharse a la misma pared al toque
        jumpBufferTimer = 0f;
        wallJumpCount++;
    }

    // =====================================================================
    // Gravedad y piso
    // =====================================================================

    private void ApplyGravity(float dt)
    {
        if (isGrounded && velocity.y < 0f)
        {
            // Un poquito hacia abajo para quedar pegado al piso en las bajadas.
            velocity.y = -2f;
            return;
        }

        if (isWallRunning)
        {
            velocity.y -= wallRunGravity * dt;
            if (velocity.y < -3f)
                velocity.y = -3f;
            return;
        }

        velocity.y -= gravity * dt;
    }

    private void AfterMove()
    {
        bool wasGrounded = isGrounded;
        isGrounded = controller.isGrounded;

        // Si te pegaste la cabeza contra un techo, dejas de subir.
        if ((controller.collisionFlags & CollisionFlags.Above) != 0 && velocity.y > 0f)
            velocity.y = 0f;

        if (isGrounded && !wasGrounded)
        {
            // Aterrizaste: se recargan los saltos en pared y el wall run.
            wallJumpsLeft = maxWallJumps;
            wallRunTimer = 0f;
            isWallRunning = false;
        }

        if (!isGrounded)
            isSliding = false;
    }

    // =====================================================================
    // Ayudas
    // =====================================================================

    /// <summary>Caminando o con sprint (Shift). Apuntando no se puede esprintar.</summary>
    private float GetMoveSpeed()
    {
        if (sprintHeld && !IsAiming())
            return sprintSpeed;

        return walkSpeed;
    }

    private bool IsAiming()
    {
        return weapon != null && weapon.IsAiming;
    }

    private Vector3 GetFlatVelocity()
    {
        return new Vector3(velocity.x, 0f, velocity.z);
    }

    /// <summary>Direccion en la que el jugador quiere moverse (segun WASD y hacia donde mira).</summary>
    private Vector3 GetWishDirection()
    {
        Vector3 direction = transform.forward * moveInput.y + transform.right * moveInput.x;
        return Vector3.ClampMagnitude(direction, 1f);
    }

    private bool FindSideWall(out RaycastHit hit)
    {
        if (CheckWall(transform.right, out hit))
            return true;

        return CheckWall(-transform.right, out hit);
    }

    private bool FindAnyWall(out RaycastHit hit)
    {
        if (FindSideWall(out hit))
            return true;

        if (CheckWall(transform.forward, out hit))
            return true;

        return CheckWall(-transform.forward, out hit);
    }

    private bool CheckWall(Vector3 direction, out RaycastHit hit)
    {
        Vector3 origin = transform.position + Vector3.up * (controller.height * 0.5f);
        float distance = controller.radius + wallCheckDistance;

        if (!RaycastIgnoringSelf(origin, direction, distance, out hit))
            return false;

        // Solo cuenta como pared si es bastante vertical (no un piso ni una rampa).
        return Mathf.Abs(hit.normal.y) < 0.3f;
    }

    private bool IsNearGround(float distance)
    {
        RaycastHit hit;
        Vector3 origin = transform.position + Vector3.up * 0.1f;
        return RaycastIgnoringSelf(origin, Vector3.down, distance + 0.1f, out hit);
    }

    /// <summary>Raycast normal, pero ignorando los colliders del propio jugador.</summary>
    private bool RaycastIgnoringSelf(Vector3 origin, Vector3 direction, float distance, out RaycastHit closestHit)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, direction, distance, wallMask, QueryTriggerInteraction.Ignore);
        return GetClosestHitNotSelf(hits, out closestHit);
    }

    private bool SphereCastIgnoringSelf(Vector3 origin, Vector3 direction, float radius, float distance, out RaycastHit closestHit)
    {
        RaycastHit[] hits = Physics.SphereCastAll(origin, radius, direction, distance, wallMask, QueryTriggerInteraction.Ignore);
        return GetClosestHitNotSelf(hits, out closestHit);
    }

    private bool GetClosestHitNotSelf(RaycastHit[] hits, out RaycastHit closestHit)
    {
        closestHit = new RaycastHit();
        bool found = false;
        float closestDistance = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].transform == transform || hits[i].transform.IsChildOf(transform))
                continue;

            if (hits[i].distance < closestDistance)
            {
                closestDistance = hits[i].distance;
                closestHit = hits[i];
                found = true;
            }
        }

        return found;
    }

    // =====================================================================
    // Red (Photon)
    // =====================================================================

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        // Ademas del agachado mandamos el estado que necesitan los sonidos
        // (pasos, slide, wall run, saltos) para que los demas los escuchen.
        // En los jugadores remotos estos valores se guardan directo en las variables,
        // asi las propiedades publicas (IsGrounded, IsSliding...) funcionan igual.
        if (stream.IsWriting)
        {
            stream.SendNext(crouchAmount);
            stream.SendNext(isGrounded);
            stream.SendNext(isSliding);
            stream.SendNext(isWallRunning);
            stream.SendNext(jumpCount);
            stream.SendNext(wallJumpCount);
            stream.SendNext(leanAmount);
            stream.SendNext(WallRunSide);
        }
        else
        {
            networkCrouchAmount = (float)stream.ReceiveNext();
            isGrounded = (bool)stream.ReceiveNext();
            isSliding = (bool)stream.ReceiveNext();
            isWallRunning = (bool)stream.ReceiveNext();
            jumpCount = (int)stream.ReceiveNext();
            wallJumpCount = (int)stream.ReceiveNext();
            networkLeanAmount = (float)stream.ReceiveNext();
            networkWallRunSide = (float)stream.ReceiveNext();
        }
    }
}
