using Photon.Pun;
using UnityEngine;

/// <summary>
/// El cuerpo que ven los DEMAS jugadores: skin, animaciones y arma en la mano.
///
/// - Skin: PlayerSkin dice cual es. Si cambia, se crea de nuevo.
/// - Animacion: cada frame mira el estado de PlayerMovement (piso, slide, wall run...),
///   decide el NOMBRE del estado del Animator y, si cambio, hace CrossFade hacia ese.
/// - Por red solo manda dos cosas: si tiene el arma levantada y el angulo arriba/abajo.
///
/// El jugador local no ve su propio cuerpo (taparia la camara), solo su sombra.
/// </summary>
[RequireComponent(typeof(PhotonView))]
[RequireComponent(typeof(PlayerSkin))]
public class PlayerAnimation : MonoBehaviourPun, IPunObservable
{
    [Header("Skin")]
    [SerializeField] private RuntimeAnimatorController animatorController;
    [Tooltip("El objeto Model del jugador: la skin se crea adentro.")]
    [SerializeField] private Transform model;
    [SerializeField] private float skinScale = 1.45f;
    [Tooltip("Baja un poco el cuerpo: el CharacterController deja un huequito con el piso (Skin Width).")]
    [SerializeField] private float groundOffset = -0.04f;

    [Header("Animacion")]
    [SerializeField] private float crossFadeTime = 0.15f;
    [Tooltip("Que tan suave cambia de direccion al caminar.")]
    [SerializeField] private float moveDampTime = 0.1f;
    [Tooltip("Despues de disparar, el arma queda levantada este tiempo.")]
    [SerializeField] private float raisedTimeAfterShot = 0.8f;
    [SerializeField] private float armsLayerSpeed = 8f;
    [Tooltip("Hasta cuantos grados arriba/abajo gira la cabeza.")]
    [SerializeField] private float maxHeadPitch = 65f;

    [Header("Arma en la mano (respecto de la mano, en metros y grados)")]
    [SerializeField] private float gunScale = 1.3f;
    [SerializeField] private float pistolScale = 1f;
    [SerializeField] private Vector3 rifleHandPosition;
    [SerializeField] private Vector3 rifleHandRotation;
    [SerializeField] private Vector3 pistolHandPosition;
    [SerializeField] private Vector3 pistolHandRotation;
    [SerializeField] private Vector3 leftPistolHandPosition;
    [SerializeField] private Vector3 leftPistolHandRotation;
    [Tooltip("Doble pistola: cuanto se abre cada brazo (grados). No hay animacion para dos pistolas.")]
    [SerializeField] private float dualArmAngle = 18f;

    // La capa 0 del Animator es el cuerpo entero. La capa 1 son solo torso y brazos.
    private const int ArmsLayer = 1;

    private PlayerMovement movement;
    private PlayerWeaponController weapon;
    private PlayerHealth health;
    private PlayerSkin playerSkin;
    private Transform cameraPivot;

    private GameObject skin;
    private GameObject skinPrefab; // de que modelo se creo, para saber si cambio
    private Animator animator;
    private PlayerRagdoll ragdoll;
    private Vector3 lastVelocity;
    private Transform chestBone;
    private Transform neckBone;
    private Transform headBone;
    private Quaternion neckRest; // como estan girados estos huesos mirando al frente
    private Quaternion headRest;
    private Transform rightHand;
    private Transform leftHand;
    private Transform rightArm;
    private Transform leftArm;

    private GunDefinition shownGun;
    private bool shownDual;
    private GameObject rightGun;
    private GameObject leftGun;
    private Transform rightMuzzle;
    private Transform leftMuzzle;

    private string currentState = "";
    private string currentArmsState = "";
    private float armsWeight;
    private float aimWeight;
    private float headWeight;
    private Vector3 lastPosition;

    // Sincronizado por Photon.
    private bool gunRaised;
    private float pitch;
    private float networkPitch;

    // Los lee FirstPersonBody.
    internal float ViewPitch => pitch;
    internal Transform HeldGun => rightGun != null ? rightGun.transform : null;
    internal Transform LeftHeldGun => leftGun != null ? leftGun.transform : null;
    internal GunDefinition HeldDefinition => shownGun;
    public GameObject Skin { get { return skin; } }
    public GameObject SkinPrefab { get { return skinPrefab; } }

    // Puntas de las armas que ven los demas. Las usa PlayerWeaponController.
    public Transform RightMuzzle { get { return rightMuzzle; } }
    public Transform LeftMuzzle { get { return leftMuzzle; } }

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        weapon = GetComponent<PlayerWeaponController>();
        health = GetComponent<PlayerHealth>();
        playerSkin = GetComponent<PlayerSkin>();
    }

    private void Start()
    {
        cameraPivot = movement.CameraPivot;
        lastPosition = transform.position;
    }

    private void Update()
    {
        if (skinPrefab != playerSkin.GetSkinPrefab())
            CreateSkin();

        if (animator == null)
            return;

        if (health.IsDead)
        {
            if (!ragdoll.Active)
            {
                UpdateGunInHand();
                ragdoll.Fall(lastVelocity);
                if (movement.IsLocal)
                    foreach (Renderer part in skin.GetComponentsInChildren<Renderer>(true))
                        part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return;
        }

        if (ragdoll.Active)
            Revive();

        if (movement.IsLocal)
            ReadLocalState();
        else
            pitch = Mathf.Lerp(pitch, networkPitch, 15f * Time.deltaTime);

        UpdateGunInHand();
        UpdateMoveParameters();
        UpdateBodyState();
        UpdateArms();
    }

    // LateUpdate corre DESPUES de que el Animator movio los huesos: aca los retocamos.
    private void LateUpdate()
    {
        if (animator == null)
            return;

        if (ragdoll.Active)
        {
            ragdoll.ApplyPose();
            FinalKillcam.Record(this, cameraPivot, pitch, true);
            return;
        }

        AimChest();

        if (shownDual)
        {
            OpenArm(rightArm, rightHand, dualArmAngle);
            OpenArm(leftArm, leftHand, -dualArmAngle);
        }

        AimHead();
        FinalKillcam.Record(this, cameraPivot, pitch, false);
    }

    // =====================================================================
    // Skin
    // =====================================================================

    private void Revive()
    {
        ragdoll.ResetPose();
        HideFromOwner(skin);
        lastPosition = transform.position;
        lastVelocity = Vector3.zero;
        currentState = currentArmsState = "";
        aimWeight = headWeight = armsWeight = 0f;
    }

    private void OnDisable()
    {
        if (skin != null && ragdoll != null && ragdoll.Active)
            Revive();
    }

    private void OnDestroy() => ragdoll?.Dispose();

    private void CreateSkin()
    {
        ragdoll?.Dispose();
        ragdoll = null;
        skinPrefab = playerSkin.GetSkinPrefab();

        // Si ya habia una skin la borramos (el arma de la mano se borra con ella).
        if (skin != null)
            Destroy(skin);

        animator = null;
        shownGun = null;
        shownDual = false;
        currentState = "";
        currentArmsState = "";

        if (skinPrefab == null)
            return;

        skin = Instantiate(skinPrefab, model);
        skin.transform.localPosition = new Vector3(0f, groundOffset, 0f);
        skin.transform.localRotation = Quaternion.identity;
        skin.transform.localScale = Vector3.one * skinScale;

        animator = skin.GetComponent<Animator>();
        animator.runtimeAnimatorController = animatorController;
        animator.applyRootMotion = false; // al jugador lo mueve PlayerMovement, no la animacion
        // Animar aunque no se vea: el Master Client necesita la cabeza en su lugar para los headshots.
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
        neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
        headBone = animator.GetBoneTransform(HumanBodyBones.Head);

        // Recien creado, el modelo mira al frente: guardamos como estan el cuello y la cabeza.
        Quaternion toLocal = Quaternion.Inverse(skin.transform.rotation);
        neckRest = toLocal * neckBone.rotation;
        headRest = toLocal * headBone.rotation;
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        rightArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        leftArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);

        ragdoll = new PlayerRagdoll(animator);
        HideFromOwner(skin);
    }

    /// <summary>El dueño no ve su propio cuerpo ni el arma de la mano: solo proyectan sombra.</summary>
    private void HideFromOwner(GameObject target)
    {
        if (!movement.IsLocal)
            return;

        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
    }

    // =====================================================================
    // Arma en la mano
    // =====================================================================

    private void UpdateGunInHand()
    {
        GunDefinition gun = health.IsDead ? null : weapon.CurrentGun;
        bool dual = !health.IsDead && weapon.IsDual;
        if (shownGun == gun && shownDual == dual)
            return;

        shownGun = gun;
        shownDual = dual;

        if (rightGun != null)
            Destroy(rightGun);
        if (leftGun != null)
            Destroy(leftGun);

        rightGun = null;
        leftGun = null;
        rightMuzzle = null;
        leftMuzzle = null;

        if (shownGun == null)
            return;

        if (IsPistol())
            rightGun = CreateGun(rightHand, pistolHandPosition, pistolHandRotation);
        else
            rightGun = CreateGun(rightHand, rifleHandPosition, rifleHandRotation);

        if (shownDual)
            leftGun = CreateGun(leftHand, leftPistolHandPosition, leftPistolHandRotation);

        rightMuzzle = PlayerWeaponController.FindMuzzle(rightGun, shownGun);
        if (leftGun != null)
            leftMuzzle = PlayerWeaponController.FindMuzzle(leftGun, shownGun);
    }

    private GameObject CreateGun(Transform hand, Vector3 position, Vector3 rotation)
    {
        GameObject gun = Instantiate(shownGun.Prefab, hand);
        gun.name = shownGun.Prefab.name; // sin "(Clone)", para encontrar el cañon por nombre

        // Los huesos del modelo estan escalados (x100): dividimos para quedar en metros.
        float boneScale = hand.lossyScale.x / transform.lossyScale.x; // relativo al jugador (el prefab puede estar escalado)
        float scale = IsPistol() ? pistolScale : gunScale;
        gun.transform.localPosition = position / boneScale;
        gun.transform.localRotation = Quaternion.Euler(rotation);
        gun.transform.localScale = Vector3.one * (scale / boneScale);

        HideFromOwner(gun);
        return gun;
    }

    private bool IsPistol()
    {
        return shownGun != null && shownGun.Type == GunType.Pistol;
    }

    // =====================================================================
    // Animator
    // =====================================================================

    private void ReadLocalState()
    {
        bool shotRecently = Time.time - weapon.LastShotTime < raisedTimeAfterShot;
        gunRaised = weapon.IsAiming || shotRecently;

        pitch = cameraPivot.localEulerAngles.x;
        if (pitch > 180f)
            pitch -= 360f; // Unity da 0..360 y queremos -90..90
    }

    /// <summary>Velocidad respecto de hacia donde mira: MoveX = costado, MoveY = adelante.</summary>
    private void UpdateMoveParameters()
    {
        if (Time.deltaTime <= 0f)
            return;

        // Calculada con la posicion: funciona igual para el local y para los remotos.
        Vector3 velocity = (transform.position - lastPosition) / Time.deltaTime;
        lastPosition = transform.position;

        lastVelocity = velocity;
        Vector3 localVelocity = transform.InverseTransformDirection(velocity);
        animator.SetFloat("MoveX", localVelocity.x, moveDampTime, Time.deltaTime);
        animator.SetFloat("MoveY", localVelocity.z, moveDampTime, Time.deltaTime);

        // En el aire la pose depende de la velocidad vertical: piernas estiradas al despegar y al
        // caer, recogidas en el medio. Asi los pies llegan al piso aunque saltes sin parar.
        animator.SetFloat("VerticalSpeed", velocity.y, 0.03f, Time.deltaTime);
    }

    private void UpdateBodyState()
    {
        string state = GetBodyState();
        if (state == currentState)
            return;

        currentState = state;
        animator.CrossFadeInFixedTime(state, crossFadeTime, 0);
    }

    /// <summary>Elige el estado del Animator. El orden importa: gana el primero que se cumple.</summary>
    private string GetBodyState()
    {
        if (movement.IsSliding)
            return "Slide";

        if (movement.IsWallRunning)
        {
            if (movement.WallRunSide < 0f)
                return "WallRun_Left";

            return "WallRun_Right";
        }

        // Los demas estados existen una vez por tipo de arma: "Rifle_Move", "Pistol_Crouch"...
        string prefix = "Unarmed";
        if (IsPistol())
            prefix = "Pistol";
        else if (shownGun != null)
            prefix = "Rifle";

        if (!movement.IsGrounded)
            return prefix + "_Air";

        if (movement.CrouchAmount > 0.5f)
            return prefix + "_Crouch";

        return prefix + "_Move";
    }

    /// <summary>
    /// Capa de torso y brazos: tapa los brazos de la animacion de caminar.
    /// La pistola siempre va apuntada; el resto de las armas solo al apuntar o disparar.
    /// </summary>
    private void UpdateArms()
    {
        string armsState = GetArmsState();
        bool useArms = armsState != "";

        if (useArms && armsState != currentArmsState)
        {
            currentArmsState = armsState;
            animator.CrossFadeInFixedTime(armsState, crossFadeTime, ArmsLayer);
        }

        float target = useArms ? 1f : 0f;
        armsWeight = Mathf.MoveTowards(armsWeight, target, armsLayerSpeed * Time.deltaTime);
        animator.SetLayerWeight(ArmsLayer, armsWeight);
    }

    /// <summary>Estado de la capa de brazos, o "" si los brazos van como en la animacion del cuerpo.</summary>
    private string GetArmsState()
    {
        if (IsGunUp())
        {
            if (IsPistol())
                return "Pistol_Aim";

            return "Rifle_Aim";
        }

        // No hay animacion de agachado sin arma: usa las piernas de la del rifle con brazos sueltos.
        if (currentState == "Unarmed_Crouch")
            return "Unarmed_Arms";

        return "";
    }

    private bool IsGunUp()
    {
        if (shownGun == null || health.IsDead || movement.IsSliding || movement.IsWallRunning)
            return false;

        return IsPistol() || gunRaised;
    }

    /// <summary>Gira el pecho para que el arma apunte hacia donde mira el jugador.</summary>
    private void AimChest()
    {
        float target = IsGunUp() ? 1f : 0f;
        aimWeight = Mathf.MoveTowards(aimWeight, target, armsLayerSpeed * Time.deltaTime);

        if (aimWeight <= 0f || rightGun == null)
            return;

        // El cañon de los modelos apunta hacia atras (-Z).
        Vector3 gunDirection = -rightGun.transform.forward;
        Vector3 lookDirection = transform.rotation * Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward;

        Quaternion correction = Quaternion.FromToRotation(gunDirection, lookDirection);
        correction = Quaternion.Slerp(Quaternion.identity, correction, aimWeight);
        chestBone.rotation = correction * chestBone.rotation;
    }

    /// <summary>
    /// Gira la cabeza hacia donde mira el jugador. El cuello hace la mitad del giro, asi no se ve quebrado.
    /// Los costados salen de transform (todo el cuerpo gira con el mouse) y arriba/abajo de pitch.
    /// </summary>
    private void AimHead()
    {
        // Tirado en el piso se ve mejor la cabeza de la animacion.
        bool canAim = !health.IsDead && !movement.IsSliding;
        headWeight = Mathf.MoveTowards(headWeight, canAim ? 1f : 0f, armsLayerSpeed * Time.deltaTime);
        if (headWeight <= 0f)
            return;

        float headPitch = Mathf.Clamp(pitch, -maxHeadPitch, maxHeadPitch);
        Quaternion look = model.rotation * Quaternion.Euler(headPitch, 0f, 0f);

        neckBone.rotation = Quaternion.Slerp(neckBone.rotation, look * neckRest, headWeight * 0.5f);
        headBone.rotation = Quaternion.Slerp(headBone.rotation, look * headRest, headWeight);
    }

    /// <summary>
    /// Doble pistola: abre el brazo hacia afuera y gira la mano al reves la misma cantidad,
    /// asi la pistola queda separada de la otra pero sigue apuntando adelante.
    /// </summary>
    private void OpenArm(Transform arm, Transform hand, float angle)
    {
        Quaternion turn = Quaternion.AngleAxis(angle * aimWeight, transform.up);
        arm.rotation = turn * arm.rotation;
        hand.rotation = Quaternion.Inverse(turn) * hand.rotation;
    }

    // =====================================================================
    // Red (Photon)
    // =====================================================================

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(gunRaised);
            stream.SendNext(pitch);
        }
        else
        {
            gunRaised = (bool)stream.ReceiveNext();
            networkPitch = (float)stream.ReceiveNext();
        }
    }
}
