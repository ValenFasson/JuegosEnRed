using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
/// <summary>
/// Local input, presentation, and predicted ammo for the player's equipped firearm.
/// The Master Client remains responsible for validating shots and damage.
///
/// El arma puede cambiar durante la partida (agarrar/soltar con F, ver PlayerInventory).
/// Doble pistola: es la MISMA arma pero "doble": cargador doble, dispara alternando
/// mano derecha / izquierda y el doble de rapido. No se puede apuntar con doble pistola.
/// </summary>
[RequireComponent(typeof(PhotonView))]
public sealed class PlayerWeaponController : MonoBehaviourPun
{
    [Header("Weapon")]
    [Tooltip("Opcional: arma con la que aparece el jugador. Vacio = aparece sin arma.")]
    [SerializeField] private GunDefinition startingGun;
    [Tooltip("Mano derecha.")]
    [SerializeField] private Transform weaponSocket;
    [Tooltip("Mano izquierda (solo se usa con doble pistola).")]
    [SerializeField] private Transform leftWeaponSocket;
    [SerializeField] private Camera aimCamera;

    [Header("Agarrar armas")]
    [SerializeField] private float pickupRange = 3f;

    private GunCombatAuthority combatAuthority;
    private PlayerInventory inventory;
    private PlayerHealth playerHealth;
    private WeaponSway weaponSway;
    private PlayerMovement movement;
    private PlayerAnimation playerAnimation;

    private GunDefinition currentGun;
    private bool isDual;

    // Una "mano" = el modelo del arma + su animacion + su cañon.
    private GameObject rightVisual;
    private Animation rightAnimation;
    private Transform rightMuzzle;
    private GameObject leftVisual;
    private Animation leftAnimation;
    private Transform leftMuzzle;

    private int magazineAmmo;
    private int reserveAmmo;
    private int requestSequence;
    private float nextLocalShotTime;
    private float lastShotTime = -100f;
    private bool isReloading;
    private float reloadStarted;
    private bool isAiming;
    private WeaponPickup lookedPickup;
    private PowerUpPickup nearbyPickup;
    private NetworkPlayerStats stats;
    private Transform releasing;
    private Vector3 releasePosition;
    private Quaternion releaseRotation;
    private float releaseStart;
    public bool IsReleasing => releasing != null;

    public GunDefinition CurrentGun => currentGun;
    public GunDefinition StartingGun => startingGun;
    public bool IsDual => isDual;
    public bool IsAiming => isAiming;
    public bool IsReloading => isReloading;
    public float ReloadProgress => isReloading && currentGun != null
        ? Mathf.Clamp01((Time.time - reloadStarted) / Mathf.Max(.001f, currentGun.ReloadTime)) : 0f;
    public float LastShotTime => lastShotTime;
    internal Transform WeaponSocket => weaponSocket;
    internal Transform LeftWeaponSocket => leftWeaponSocket;
    public Transform RightVisual => rightVisual != null ? rightVisual.transform : null;
    public Transform LeftVisual => leftVisual != null ? leftVisual.transform : null;
    public int MagazineAmmo => magazineAmmo;
    public int ReserveAmmo => reserveAmmo;
    public float AimMovementMultiplier => currentGun != null ? currentGun.AimMovementMultiplier : 1f;

    // Con doble pistola el cargador y la reserva son el doble, y se dispara el doble de rapido.
    public int MagazineSize => currentGun == null ? 0 : currentGun.MagazineSize * (isDual ? 2 : 1);
    public int MaxReserveAmmo => currentGun == null ? 0 : currentGun.MaxReserveAmmo * (isDual ? 2 : 1);
    public float CadenceSeconds => currentGun == null ? 0f : currentGun.CadenceSeconds * (isDual ? 0.5f : 1f);

    private bool IsLocalPlayer => !PhotonNetwork.InRoom || photonView.IsMine;

    private void Awake()
    {
        combatAuthority = GetComponent<GunCombatAuthority>();
        inventory = GetComponent<PlayerInventory>();
        playerHealth = GetComponent<PlayerHealth>();
        stats = GetComponent<NetworkPlayerStats>();
        movement = GetComponent<PlayerMovement>();
        playerAnimation = GetComponent<PlayerAnimation>();
        if (aimCamera == null)
            aimCamera = GetComponentInChildren<Camera>(true);
        if (weaponSocket != null)
            weaponSway = weaponSocket.GetComponentInParent<WeaponSway>();
    }

    private void Start()
    {
        if (startingGun != null && (!PhotonNetwork.InRoom || GetComponent<ShooterCombatLifecycle>() == null))
        {
            SetWeapon(startingGun, false);
            magazineAmmo = startingGun.MagazineSize;
            reserveAmmo = startingGun.MaxReserveAmmo;
        }
    }

    // Sólo anticipamos el gesto de soltar. El Master sigue validando el
    // inventario y es el único que genera un arma recogible.
    public void BeginRelease()
    {
        releasing = isDual ? LeftVisual : RightVisual;
        if (releasing == null) return;
        releaseStart = Time.unscaledTime;
        releasePosition = releasing.localPosition;
        releaseRotation = releasing.localRotation;
        isAiming = false;
    }

    private void EndRelease()
    {
        if (releasing == null) return;
        releasing.SetLocalPositionAndRotation(releasePosition, releaseRotation);
        releasing = null;
    }

    private void Update()
    {
        if (IsReleasing)
        {
            float elapsed = Time.unscaledTime - releaseStart;
            if (elapsed < 0.65f && ShooterCombatLifecycle.InputAvailable && (playerHealth == null || !playerHealth.IsDead))
            {
                float t = 1f - Mathf.Exp(-18f * (elapsed + Time.unscaledDeltaTime));
                releasing.SetLocalPositionAndRotation(
                    releasePosition + new Vector3(0f, 0.12f, 0.5f) * t,
                    releaseRotation * Quaternion.Euler(-12f * t, 0f, 55f * t));
                return;
            }
            // Solicitud rechazada o cambio de fase sin confirmación.
            EndRelease();
        }

        if (!IsLocalPlayer || !ShooterCombatLifecycle.InputAvailable || (playerHealth != null && playerHealth.IsDead))
        {
            isAiming = false;
            lookedPickup = null;
            nearbyPickup = null;
            return;
        }

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;

        lookedPickup = FindPickupInFront();
        nearbyPickup = stats != null ? PowerUpPickup.FindNearest(stats) : null;

        if (keyboard != null && keyboard.fKey.wasPressedThisFrame)
            Interact();

        if (currentGun == null || IsReleasing)
        {
            isAiming = false;
            return;
        }

        if (mouse != null)
        {
            // Apuntar con click derecho (no con doble pistola ni recargando).
            isAiming = mouse.rightButton.isPressed && !isDual && !isReloading;

            bool shouldFire = currentGun.FireMode == GunFireMode.Automatic
                ? mouse.leftButton.isPressed
                : mouse.leftButton.wasPressedThisFrame;

            if (shouldFire)
                TryFire();
        }

        if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            TryReload();
    }

    // =====================================================================
    // Cambiar de arma (lo llama PlayerInventory en todos los clientes)
    // =====================================================================

    /// <summary>Pone un arma en la mano (o ninguna si gun es null).</summary>
    public void SetWeapon(GunDefinition gun, bool dual)
    {
        ResetLocalRequests();
        currentGun = gun;
        isDual = gun != null && dual;
        isReloading = false;
        isAiming = false;
        StopAllCoroutines();

        if (gun == null)
        {
            magazineAmmo = 0;
            reserveAmmo = 0;
        }

        // Los modelos en primera persona solo los ve el jugador local.
        if (!IsLocalPlayer)
            return;

        DestroyVisuals();

        if (gun == null)
            return;

        rightVisual = CreateVisual(weaponSocket, out rightAnimation, out rightMuzzle);
        if (isDual)
            leftVisual = CreateVisual(leftWeaponSocket, out leftAnimation, out leftMuzzle);

        PlayAnimation(rightAnimation, currentGun.Animations.Equip);
        PlayAnimation(leftAnimation, currentGun.Animations.Equip);
        PlaySound(currentGun.Audio.Equip);
    }

    private GameObject CreateVisual(Transform socket, out Animation animation, out Transform muzzle)
    {
        animation = null;
        muzzle = null;

        if (currentGun.Prefab == null || socket == null)
            return null;

        GameObject visual = Instantiate(currentGun.Prefab, socket);
        visual.name = currentGun.Prefab.name; // sin "(Clone)", para encontrar el cañon por nombre
        visual.transform.localPosition = currentGun.FirstPersonPosition;
        visual.transform.localRotation = Quaternion.identity;
        foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (Rigidbody body in visual.GetComponentsInChildren<Rigidbody>(true)) { body.isKinematic = true; body.useGravity = false; }

        // El arma en primera persona no proyecta sombra (se veia una mancha rara en el piso).
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        animation = visual.GetComponentInChildren<Animation>(true);
        muzzle = FindMuzzle(visual, currentGun);

        return visual;
    }

    /// <summary>Busca la punta del cañon en un modelo de arma ya creado.</summary>
    public static Transform FindMuzzle(GameObject visual, GunDefinition gun)
    {
        Transform muzzle = FindEquivalentChild(visual.transform, gun.MuzzlePoint);
        if (muzzle == null)
            muzzle = FindChildByName(visual.transform, "Muzzle");

        return muzzle;
    }

    /// <summary>
    /// Punta del arma que hace el disparo numero "sequence" (null si no hay).
    /// El que dispara usa su arma en primera persona; los demas, la que el jugador tiene en la mano.
    /// </summary>
    public Transform GetMuzzle(int sequence)
    {
        bool left = IsLeftShot(sequence);

        if (IsLocalPlayer)
            return left ? leftMuzzle : rightMuzzle;

        if (playerAnimation == null)
            return null;

        return left ? playerAnimation.LeftMuzzle : playerAnimation.RightMuzzle;
    }

    // Doble pistola: los disparos pares salen de la izquierda. Como el numero de disparo viaja
    // por red, todos los clientes saben de que mano salio.
    private bool IsLeftShot(int sequence)
    {
        return isDual && sequence % 2 == 0;
    }

    private void DestroyVisuals()
    {
        if (rightVisual != null)
            Destroy(rightVisual);
        if (leftVisual != null)
            Destroy(leftVisual);

        rightVisual = null;
        leftVisual = null;
        rightAnimation = null;
        leftAnimation = null;
        rightMuzzle = null;
        leftMuzzle = null;
    }

    // =====================================================================
    // Agarrar / soltar con F
    // =====================================================================

    private void Interact()
    {
        if (inventory == null || aimCamera == null)
            return;

        if (nearbyPickup != null && (lookedPickup == null ||
            (nearbyPickup.transform.position - transform.position).sqrMagnitude <=
            (lookedPickup.transform.position - transform.position).sqrMagnitude))
            nearbyPickup.RequestCollection(stats);
        else if (lookedPickup != null)
            inventory.RequestPickup(lookedPickup);
        else if (currentGun != null)
            inventory.RequestDrop(aimCamera.transform.position, aimCamera.transform.forward);
    }

    /// <summary>Busca un arma tirada justo adelante de la mira.</summary>
    private WeaponPickup FindPickupInFront()
    {
        if (aimCamera == null)
            return null;

        Ray ray = new Ray(aimCamera.transform.position, aimCamera.transform.forward);
        RaycastHit[] hits = Physics.SphereCastAll(ray, 0.2f, pickupRange, ~PlayerRagdoll.Mask, QueryTriggerInteraction.Ignore);

        // Nos quedamos con lo mas cercano que no sea nuestro propio cuerpo.
        RaycastHit closest = new RaycastHit();
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].transform == transform || hits[i].transform.IsChildOf(transform))
                continue;

            if (!found || hits[i].distance < closest.distance)
            {
                closest = hits[i];
                found = true;
            }
        }

        if (!found)
            return null;

        WeaponPickup pickup = closest.collider.GetComponentInParent<WeaponPickup>();
        if (pickup == null || !pickup.CanCollect(transform, pickupRange))
            return null;

        return pickup;
    }

    // =====================================================================
    // Disparar y recargar
    // =====================================================================

    private void TryFire()
    {
        if (currentGun == null || !ShooterCombatLifecycle.InputAvailable ||
            (playerHealth != null && playerHealth.IsDead))
            return;

        // En el slide y en el wall run no se puede disparar.
        if (movement != null && (movement.IsSliding || movement.IsWallRunning))
            return;
        if (currentGun.FireMode == GunFireMode.Burst || isReloading || Time.time < nextLocalShotTime)
            return;

        if (magazineAmmo <= 0)
        {
            PlaySound(currentGun.Audio.Empty);
            return;
        }

        if (aimCamera == null)
        {
            Debug.LogError("PlayerWeaponController: no se encontró la cámara para apuntar.", this);
            return;
        }

        if (combatAuthority == null)
        {
            Debug.LogError("PlayerWeaponController: falta GunCombatAuthority en el jugador.", this);
            return;
        }

        nextLocalShotTime = Time.time + CadenceSeconds;
        lastShotTime = Time.time;
        magazineAmmo--;
        int sequence = ++requestSequence;

        // Con doble pistola se alterna la mano que dispara.
        Animation shootingAnimation = rightAnimation;
        Transform shootingMuzzle = rightMuzzle;
        if (IsLeftShot(sequence))
        {
            shootingAnimation = leftAnimation;
            shootingMuzzle = leftMuzzle;
        }

        PlaySound(currentGun.Audio.Shot);
        PlayAnimation(shootingAnimation, currentGun.Animations.Fire);
        SpawnEffect(currentGun.Effects.Muzzle, shootingMuzzle != null ? shootingMuzzle.position : aimCamera.transform.position,
            shootingMuzzle != null ? shootingMuzzle.rotation : aimCamera.transform.rotation);

        // Patada visual del arma y de la camara. Recoil.y del arma = cuanto patea (en grados).
        if (weaponSway != null)
            weaponSway.Kick(currentGun.Recoil.y);

        Vector3 origin = aimCamera.transform.position;
        Vector3 direction = aimCamera.transform.forward.normalized;

        combatAuthority.RequestShot(currentGun, sequence, origin, direction);

        // Si no somos el Master Client, mostramos ya mismo una bala visual
        // (la que hace daño la simula el Master Client).
        if (currentGun.UseProjectile && PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
            SpawnLocalVisualBullet(origin, direction, sequence);
    }

    private void SpawnLocalVisualBullet(Vector3 origin, Vector3 direction, int sequence)
    {
        // Una bala por perdigon (la escopeta tira varias). El desvio es al azar,
        // asi que no coincide exacto con el del Master Client: estas son solo visuales.
        for (int i = 0; i < currentGun.ProjectilesPerShot; i++)
        {
            Vector3 pelletDirection = currentGun.GetSpreadDirection(direction);
            combatAuthority.SpawnBullet(currentGun, origin, pelletDirection, false, 0, sequence);
        }
    }

    private void TryReload()
    {
        if (currentGun == null || !ShooterCombatLifecycle.InputAvailable || (playerHealth != null && playerHealth.IsDead)) return;
        if (isReloading || magazineAmmo >= MagazineSize || reserveAmmo <= 0)
            return;

        if (combatAuthority == null)
        {
            Debug.LogError("PlayerWeaponController: falta GunCombatAuthority en el jugador.", this);
            return;
        }

        reloadStarted = Time.time;
        isReloading = true;
        PlaySound(currentGun.Audio.Reload);
        PlayAnimation(rightAnimation, currentGun.Animations.Reload);
        PlayAnimation(leftAnimation, currentGun.Animations.Reload);
        combatAuthority.RequestReload(currentGun, ++requestSequence);
        StartCoroutine(FinishLocalReload(currentGun.ReloadTime));
    }

    private IEnumerator FinishLocalReload(float duration)
    {
        yield return new WaitForSeconds(duration);
        isReloading = false;
    }

    /// <summary>
    /// Called only with the ammo state confirmed by the Master Client.
    /// sequence = numero del ultimo pedido (disparo/recarga) que proceso el Master. 0 = aviso del Master
    /// que no responde a un pedido (recarga terminada, arma nueva).
    /// </summary>
    public void ApplyAuthoritativeAmmo(int sequence, int authoritativeMagazine, int authoritativeReserve, string gunName)
    {
        // Balas de otra arma (por ejemplo la que acabas de soltar, que termino de recargar): se ignoran.
        if (currentGun == null || currentGun.GunName != gunName)
            return;

        // Respuesta vieja: todavia hay disparos nuestros en camino que el Master no proceso.
        // Si la aplicaramos, el numero "saltaria" para arriba. Nos quedamos con nuestra cuenta
        // hasta que llegue la respuesta al ultimo pedido.
        if (sequence != 0 && sequence < requestSequence)
            return;

        magazineAmmo = Mathf.Clamp(authoritativeMagazine, 0, MagazineSize);
        reserveAmmo = Mathf.Clamp(authoritativeReserve, 0, MaxReserveAmmo);
    }

    // =====================================================================
    // Cartel "F - Agarrar"
    // =====================================================================

    /// <summary>Texto del cartel de abajo de la mira ("" si no hay nada para agarrar). Lo muestra el PlayerHUD.</summary>
    public string GetPickupPrompt()
    {
        if (!IsLocalPlayer ||
            !ShooterCombatLifecycle.InputAvailable)
            return string.Empty;

        if (nearbyPickup != null && (lookedPickup == null ||
            (nearbyPickup.transform.position -
            transform.position).sqrMagnitude <=
            (lookedPickup.transform.position -
            transform.position).sqrMagnitude))
        {
            return LocalizationSettings.StringDatabase
               .GetLocalizedString(
    "UI",
    "PickupPrompt",
    new object[] { nearbyPickup.DisplayName });
        }

        if (lookedPickup == null)
            return string.Empty;

        string key = currentGun == lookedPickup.Gun &&
            currentGun.CanDualWield && !isDual
            ? "DualPickupPrompt"
            : "PickupPrompt";

        return LocalizationSettings.StringDatabase
           .GetLocalizedString(
    "UI", key, new object[] { lookedPickup.Gun.DisplayName });
    }

    // =====================================================================
    // Ayudas
    // =====================================================================

    public void ResetLocalRequests()
    {
        EndRelease();
        requestSequence = 0;
        nextLocalShotTime = 0f;
        isReloading = false;
        isAiming = false;
        lookedPickup = null;
        nearbyPickup = null;
        StopAllCoroutines();
    }

    private void PlaySound(AudioClip clip)
    {
        if (clip == null)
            return;

        Vector3 soundPosition = aimCamera != null
            ? aimCamera.transform.position
            : transform.position;

        AudioSource.PlayClipAtPoint(clip, soundPosition, 1f);
    }

    private static void PlayAnimation(Animation animation, AnimationClip clip)
    {
        if (clip == null || animation == null)
            return;

        if (animation.GetClip(clip.name) == null)
            animation.AddClip(clip, clip.name);

        animation.Play(clip.name);
    }

    private static void SpawnEffect(GameObject effect, Vector3 position, Quaternion rotation)
    {
        if (effect == null)
            return;

        GameObject instance = Instantiate(effect, position, rotation);
        Destroy(instance, 3f);
    }

    private static Transform FindChildByName(Transform root, string childName)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == childName)
                return child;
        }

        return null;
    }

    private static Transform FindEquivalentChild(Transform instanceRoot, Transform prefabPoint)
    {
        if (prefabPoint == null)
            return null;

        string path = prefabPoint.name;
        Transform parent = prefabPoint.parent;
        while (parent != null)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
        }

        if (path.StartsWith(instanceRoot.name + "/"))
            path = path.Substring(instanceRoot.name.Length + 1);

        return instanceRoot.Find(path);
    }
}

