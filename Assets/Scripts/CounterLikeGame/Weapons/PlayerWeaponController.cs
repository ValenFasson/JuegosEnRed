using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;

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
    [SerializeField] private AudioSource audioSource;

    [Header("Agarrar armas")]
    [SerializeField] private float pickupRange = 3f;

    private GunCombatAuthority combatAuthority;
    private PlayerInventory inventory;
    private PlayerHealth playerHealth;
    private WeaponSway weaponSway;

    private GunDefinition currentGun;
    private bool isDual;

    // Una "mano" = el modelo del arma + su animacion + su cañon.
    private GameObject rightVisual;
    private Animation rightAnimation;
    private Transform rightMuzzle;
    private GameObject leftVisual;
    private Animation leftAnimation;
    private Transform leftMuzzle;
    private bool fireLeftNext;

    private int magazineAmmo;
    private int reserveAmmo;
    private int requestSequence;
    private float nextLocalShotTime;
    private bool isReloading;
    private bool isAiming;
    private WeaponPickup lookedPickup;
    private PowerUpPickup nearbyPickup;
    private NetworkPlayerStats stats;

    public GunDefinition CurrentGun => currentGun;
    public GunDefinition StartingGun => startingGun;
    public bool IsDual => isDual;
    public bool IsAiming => isAiming;
    public bool IsReloading => isReloading;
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

    private void Update()
    {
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

        if (currentGun == null)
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
        fireLeftNext = false;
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
        muzzle = FindEquivalentChild(visual.transform, currentGun.MuzzlePoint);

        if (muzzle == null)
            muzzle = FindChildByName(visual.transform, "Muzzle");

        return visual;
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
        RaycastHit[] hits = Physics.SphereCastAll(ray, 0.2f, pickupRange, ~0, QueryTriggerInteraction.Ignore);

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
        if (currentGun == null || !ShooterCombatLifecycle.InputAvailable || (playerHealth != null && playerHealth.IsDead)) return;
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
        magazineAmmo--;

        // Con doble pistola se alterna la mano que dispara.
        Animation shootingAnimation = rightAnimation;
        Transform shootingMuzzle = rightMuzzle;
        if (isDual && fireLeftNext)
        {
            shootingAnimation = leftAnimation;
            shootingMuzzle = leftMuzzle;
        }
        fireLeftNext = isDual && !fireLeftNext;

        PlaySound(currentGun.Audio.Shot);
        PlayAnimation(shootingAnimation, currentGun.Animations.Fire);
        SpawnEffect(currentGun.Effects.Muzzle, shootingMuzzle != null ? shootingMuzzle.position : aimCamera.transform.position,
            shootingMuzzle != null ? shootingMuzzle.rotation : aimCamera.transform.rotation);

        // Patada visual del arma y de la camara. Recoil.y del arma = cuanto patea (en grados).
        if (weaponSway != null)
            weaponSway.Kick(currentGun.Recoil.y);

        Vector3 origin = aimCamera.transform.position;
        Vector3 direction = aimCamera.transform.forward.normalized;
        int sequence = ++requestSequence;

        combatAuthority.RequestShot(currentGun, sequence, origin, direction);

        // Si no somos el Master Client, mostramos ya mismo una bala visual que sale del cañon
        // (la que hace daño la simula el Master Client).
        if (currentGun.UseProjectile && PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
            SpawnLocalVisualBullet(shootingMuzzle, origin, direction, sequence);
    }

    private void SpawnLocalVisualBullet(Transform muzzle, Vector3 cameraOrigin, Vector3 cameraDirection, int sequence)
    {
        // Una bala por perdigon (la escopeta tira varias). El desvio es al azar,
        // asi que no coincide exacto con el del Master Client: estas son solo visuales.
        for (int i = 0; i < currentGun.ProjectilesPerShot; i++)
        {
            Vector3 pelletDirection = currentGun.GetSpreadDirection(cameraDirection);
            Vector3 start = cameraOrigin;
            Vector3 direction = pelletDirection;

            // Sale del cañon pero apunta al mismo punto que la mira.
            if (muzzle != null)
            {
                Vector3 aimPoint = cameraOrigin + pelletDirection * currentGun.Range;
                start = muzzle.position;
                direction = (aimPoint - start).normalized;
            }

            combatAuthority.SpawnBullet(currentGun, start, direction, false, 0, sequence);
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

    private void OnGUI()
    {
        if (!IsLocalPlayer || !ShooterCombatLifecycle.InputAvailable)
            return;

        if (nearbyPickup != null && (lookedPickup == null ||
            (nearbyPickup.transform.position - transform.position).sqrMagnitude <=
            (lookedPickup.transform.position - transform.position).sqrMagnitude))
        {
            GUI.Label(new Rect(Screen.width * 0.5f - 125f, Screen.height * 0.5f + 40f, 300f, 25f),
                "[F] Recoger " + nearbyPickup.DisplayName);
            return;
        }
        if (lookedPickup == null) return;

        string text = "[F] Agarrar " + lookedPickup.Gun.GunName;
        if (currentGun == lookedPickup.Gun && currentGun.CanDualWield && !isDual)
            text = "[F] Doble " + lookedPickup.Gun.GunName;

        GUI.Label(new Rect(Screen.width * 0.5f - 100f, Screen.height * 0.5f + 40f, 200f, 25f), text);
    }

    // =====================================================================
    // Ayudas
    // =====================================================================

    public void ResetLocalRequests()
    {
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

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        if (audioSource != null)
            audioSource.PlayOneShot(clip);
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

