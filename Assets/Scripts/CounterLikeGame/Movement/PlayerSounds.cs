using Photon.Pun;
using UnityEngine;

/// <summary>
/// Todos los sonidos del jugador en un solo lugar:
/// pasos, salto, aterrizaje, agacharse/pararse, slide, wall run, wall jump,
/// hitmarker (cuando le pegas a alguien) y kill.
///
/// Como funciona en red:
/// - Los sonidos de movimiento se calculan mirando el estado de PlayerMovement
///   (en el, el estado de los jugadores remotos llega por Photon), asi que todos
///   escuchan los pasos y saltos de todos sin mandar mensajes extra.
/// - El jugador local escucha sus sonidos en 2D (como en los FPS),
///   los demas jugadores suenan en 3D (se escuchan segun la distancia).
///
/// Los sonidos del arma (disparo, recarga, sin balas) estan en el GunDefinition de cada arma.
/// Para poner sonidos: arrastralos a los campos de este componente en el prefab.
/// Si un campo esta vacio, simplemente no suena nada.
/// </summary>
[RequireComponent(typeof(PlayerMovement))]
public class PlayerSounds : MonoBehaviour
{
    /// <summary>Los sonidos del jugador local (para el hitmarker).</summary>
    public static PlayerSounds Local;

    [Header("Pasos")]
    [Tooltip("Se elige uno al azar en cada paso, asi no suena repetitivo.")]
    [SerializeField] private AudioClip[] footsteps;
    [Tooltip("Metros recorridos entre un paso y el siguiente.")]
    [SerializeField] private float stepDistance = 2.4f;
    [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.5f;
    [SerializeField, Range(0f, 1f)] private float crouchFootstepVolume = 0.2f;

    [Header("Salto y aterrizaje")]
    [SerializeField] private AudioClip jump;
    [SerializeField] private AudioClip wallJump;
    [SerializeField] private AudioClip land;
    [Tooltip("Velocidad de caida minima para que suene el aterrizaje.")]
    [SerializeField] private float minLandSpeed = 4f;
    [SerializeField, Range(0f, 1f)] private float jumpVolume = 0.6f;

    [Header("Agacharse")]
    [SerializeField] private AudioClip crouchDown;
    [SerializeField] private AudioClip crouchUp;
    [SerializeField, Range(0f, 1f)] private float crouchVolume = 0.4f;

    [Header("Slide")]
    [SerializeField] private AudioClip slideStart;
    [Tooltip("Sonido en loop mientras dura el slide (por ejemplo roce contra el piso).")]
    [SerializeField] private AudioClip slideLoop;
    [SerializeField, Range(0f, 1f)] private float slideVolume = 0.6f;

    [Header("Wall run")]
    [Tooltip("Sonido en loop mientras corres por la pared.")]
    [SerializeField] private AudioClip wallRunLoop;
    [SerializeField, Range(0f, 1f)] private float wallRunVolume = 0.5f;

    [Header("Combate (solo lo escucha el que pega)")]
    [SerializeField] private AudioClip hitmarker;
    [SerializeField] private AudioClip kill;
    [SerializeField, Range(0f, 1f)] private float hitVolume = 0.8f;

    [Header("3D (como escuchas a los otros jugadores)")]
    [SerializeField] private float minDistance = 2f;
    [SerializeField] private float maxDistance = 40f;

    private PlayerMovement movement;
    private AudioSource oneShotSource;
    private AudioSource loopSource;

    // Estado del frame anterior, para darnos cuenta cuando algo cambia.
    private bool wasGrounded = true;
    private bool wasCrouched;
    private bool wasSliding;
    private int lastJumpCount;
    private int lastWallJumpCount;

    private Vector3 lastPosition;
    private float distanceSinceStep;
    private float fastestFallSpeed;
    private float lastHitTime;

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();

        oneShotSource = CreateSource();
        loopSource = CreateSource();
        loopSource.loop = true;
    }

    private void Start()
    {
        // El jugador local se escucha en 2D, los demas en 3D.
        float spatial = movement.IsLocal ? 0f : 1f;
        oneShotSource.spatialBlend = spatial;
        loopSource.spatialBlend = spatial;

        if (movement.IsLocal)
            Local = this;

        lastPosition = transform.position;
        lastJumpCount = movement.JumpCount;
        lastWallJumpCount = movement.WallJumpCount;
    }

    private void OnDestroy()
    {
        if (Local == this)
            Local = null;
    }

    private void Update()
    {
        // Velocidad calculada con la posicion: funciona igual para el local y para los remotos.
        Vector3 moved = transform.position - lastPosition;
        lastPosition = transform.position;

        float verticalSpeed = 0f;
        if (Time.deltaTime > 0f)
            verticalSpeed = moved.y / Time.deltaTime;

        moved.y = 0f;
        float flatDistance = moved.magnitude;

        // Si se teletransporto (respawn o correccion de red), no cuenta como pasos.
        if (flatDistance > 3f)
            flatDistance = 0f;

        UpdateFootsteps(flatDistance);
        UpdateJumpAndLand(verticalSpeed);
        UpdateCrouch();
        UpdateLoops();
    }

    // =====================================================================
    // Movimiento
    // =====================================================================

    private void UpdateFootsteps(float flatDistance)
    {
        bool walking = movement.IsGrounded && !movement.IsSliding;
        if (!walking)
        {
            distanceSinceStep = 0f;
            return;
        }

        distanceSinceStep += flatDistance;
        if (distanceSinceStep >= stepDistance)
        {
            distanceSinceStep = 0f;

            float volume = footstepVolume;
            if (movement.CrouchAmount > 0.5f)
                volume = crouchFootstepVolume;

            PlayRandom(footsteps, volume);
        }
    }

    private void UpdateJumpAndLand(float verticalSpeed)
    {
        // Saltos: los contadores suben cada vez que PlayerMovement hace un salto.
        if (movement.JumpCount != lastJumpCount)
        {
            lastJumpCount = movement.JumpCount;
            Play(jump, jumpVolume);
        }

        if (movement.WallJumpCount != lastWallJumpCount)
        {
            lastWallJumpCount = movement.WallJumpCount;
            if (wallJump != null)
                Play(wallJump, jumpVolume);
            else
                Play(jump, jumpVolume);
        }

        // Mientras estas en el aire guardamos la caida mas rapida.
        if (!movement.IsGrounded)
        {
            if (-verticalSpeed > fastestFallSpeed)
                fastestFallSpeed = -verticalSpeed;
        }

        // Aterrizaje: estabas en el aire y ahora tocas el piso.
        if (movement.IsGrounded && !wasGrounded)
        {
            if (fastestFallSpeed >= minLandSpeed)
                Play(land, jumpVolume);

            fastestFallSpeed = 0f;
            distanceSinceStep = 0f;
        }

        wasGrounded = movement.IsGrounded;
    }

    private void UpdateCrouch()
    {
        bool isCrouched = movement.CrouchAmount > 0.5f;

        // El slide tiene su propio sonido, asi que no suena el de agacharse.
        if (movement.IsSliding && !wasSliding)
            Play(slideStart, slideVolume);
        else if (isCrouched && !wasCrouched && !movement.IsSliding)
            Play(crouchDown, crouchVolume);
        else if (!isCrouched && wasCrouched)
            Play(crouchUp, crouchVolume);

        wasCrouched = isCrouched;
        wasSliding = movement.IsSliding;
    }

    /// <summary>Sonidos que se repiten mientras dura algo (slide y wall run).</summary>
    private void UpdateLoops()
    {
        AudioClip wantedClip = null;
        float wantedVolume = 0f;

        if (movement.IsSliding)
        {
            wantedClip = slideLoop;
            wantedVolume = slideVolume;
        }
        else if (movement.IsWallRunning)
        {
            wantedClip = wallRunLoop;
            wantedVolume = wallRunVolume;
        }

        if (wantedClip == null)
        {
            if (loopSource.isPlaying)
                loopSource.Stop();
            return;
        }

        if (loopSource.clip != wantedClip || !loopSource.isPlaying)
        {
            loopSource.clip = wantedClip;
            loopSource.Play();
        }

        loopSource.volume = wantedVolume;
    }

    // =====================================================================
    // Llamados desde otros scripts
    // =====================================================================

    /// <summary>Lo llama PlayerHealth cuando el jugador local le pego a alguien.</summary>
    public void PlayHit(bool killed)
    {
        if (killed && kill != null)
        {
            Play(kill, hitVolume);
            return;
        }

        // La escopeta pega varios perdigones juntos: que no suenen todos a la vez.
        if (Time.time - lastHitTime < 0.05f)
            return;

        lastHitTime = Time.time;
        Play(hitmarker, hitVolume);
    }

    /// <summary>Para sonidos del arma de los otros jugadores (por ejemplo su disparo).</summary>
    public void PlayClip(AudioClip clip, float volume)
    {
        Play(clip, volume);
    }

    // =====================================================================
    // Ayudas
    // =====================================================================

    private AudioSource CreateSource()
    {
        GameObject sourceObject = gameObject;
        if (GetComponent<Shooter.Chat.PlayerProximityVoice>() != null)
        {
            // OnAudioFilterRead only supports one AudioSource on the same GameObject.
            // Keep the FPS voice output isolated; legacy players keep their current setup.
            sourceObject = new GameObject("Player Sound");
            sourceObject.transform.SetParent(transform, false);
        }

        AudioSource source = sourceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        return source;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip == null)
            return;

        oneShotSource.PlayOneShot(clip, volume);
    }

    private void PlayRandom(AudioClip[] clips, float volume)
    {
        if (clips == null || clips.Length == 0)
            return;

        AudioClip clip = clips[Random.Range(0, clips.Length)];

        // Un poquito de variacion de volumen para que no suene siempre igual.
        Play(clip, volume * Random.Range(0.85f, 1f));
    }
}
