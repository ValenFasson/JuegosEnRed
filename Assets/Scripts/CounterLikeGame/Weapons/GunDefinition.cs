using UnityEngine;
using UnityEngine.Localization;

/// <summary>
/// Inspector-configurable, shared weapon definition. Do not store per-player ammo here.
/// </summary>
[CreateAssetMenu(fileName = "GunDefinition", menuName = "Weapons/Gun Definition")]
public sealed class GunDefinition : ScriptableObject, IGun
{
    [Header("Identity")]
    [SerializeField] private string gunName;
    [SerializeField] private string displayNameKey;
    private LocalizedString localizedName;
    private string displayName;
    [SerializeField] private GunType type;
    [SerializeField] private Sprite icon;

    [Header("Firing")]
    [SerializeField] private GunFireMode fireMode = GunFireMode.SemiAutomatic;
    [SerializeField, Min(0.01f)] private float cadenceSeconds = 0.25f;
    [SerializeField, Min(0f)] private float range = 60f;
    [SerializeField, Min(1)] private int projectilesPerShot = 1;
    [SerializeField, Min(0f), Tooltip("Desvio maximo de cada bala en grados (escopeta: alto, sniper: 0).")]
    private float spreadAngle;

    [Header("Projectile")]
    [SerializeField, Tooltip("Si esta activo dispara una bala que viaja (Bullet) en vez de un raycast instantaneo.")]
    private bool useProjectile;
    [SerializeField] private Bullet projectilePrefab;
    [SerializeField, Min(1f)] private float projectileSpeed = 90f;
    [SerializeField, Min(0f), Tooltip("0 = la bala va derecho. Mas alto = cae mas.")]
    private float projectileGravity;

    [Header("Damage")]
    [SerializeField, Min(0f)] private float baseDamage = 25f;
    [SerializeField, Min(1f)] private float headshotMultiplier = 2f;

    [Header("Ammo")]
    [SerializeField, Min(1)] private int magazineSize = 12;
    [SerializeField, Min(0)] private int maxReserveAmmo = 24;
    [SerializeField, Min(0f)] private float reloadTime = 1.5f;

    [Header("Handling")]
    [SerializeField, Min(0f)] private float equipTime = 0.25f;
    [SerializeField, Tooltip("X = yaw and Y = pitch kick per shot.")] private Vector2 recoil;
    [SerializeField, Range(0f, 1f)] private float aimMovementMultiplier = 0.8f;
    [SerializeField, Tooltip("Si se puede agarrar una segunda igual para tener una en cada mano.")]
    private bool canDualWield;

    [Header("Aiming")]
    [SerializeField, Tooltip("Cuanto se mueve el arma al apuntar para quedar centrada (lo usa WeaponSway).")]
    private Vector3 aimPosition = new Vector3(-0.229f, 0.05f, -0.04f);
    [SerializeField, Range(0.2f, 1f), Tooltip("FOV al apuntar = FOV normal x esto. Mas chico = mas zoom.")]
    private float aimFovMultiplier = 0.8f;
    [SerializeField, Tooltip("Al apuntar se esconde el arma y se ve la mira de francotirador.")]
    private bool useScope;

    [Header("Presentation")]
    [SerializeField] private GameObject prefab;
    [SerializeField, Min(0.1f), Tooltip("Escala del arma en el mapa y al soltarla.")]
    private float pickupScale = 1.6f;
    [SerializeField] private Vector3 firstPersonPosition;
    [SerializeField, Tooltip("Correccion de la mano derecha para esta arma (se suma al agarre de FirstPersonBody).")]
    private Vector3 rightHandOffset;
    [SerializeField, Tooltip("Correccion de la mano izquierda para esta arma.")]
    private Vector3 leftHandOffset;
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private GunAnimationSet animations;
    [SerializeField] private GunAudioSet audio;
    [SerializeField] private GunEffectSet effects;

    // Photon y el inventario necesitan el mismo identificador en todos los idiomas.
    public string GunName => gunName;

    // Una sola suscripcion por arma, compartida por el HUD y todos sus pickups.
    public string DisplayName
    {
        get
        {
            if (localizedName == null && !string.IsNullOrEmpty(displayNameKey))
            {
                localizedName = new LocalizedString("UI", displayNameKey);
                localizedName.StringChanged += SetDisplayName;
            }
            return string.IsNullOrEmpty(displayName) ? gunName : displayName;
        }
    }

    private void SetDisplayName(string value) => displayName = value;

    private void OnDisable()
    {
        if (localizedName != null) localizedName.StringChanged -= SetDisplayName;
        localizedName = null;
        displayName = null;
    }

    public GunType Type => type;
    public Sprite Icon => icon;

    public GunFireMode FireMode => fireMode;
    public float CadenceSeconds => cadenceSeconds;
    public float Range => range;
    public int ProjectilesPerShot => projectilesPerShot;

    public bool UseProjectile => useProjectile && projectilePrefab != null;
    public Bullet ProjectilePrefab => projectilePrefab;
    public float ProjectileSpeed => projectileSpeed;
    public float ProjectileGravity => projectileGravity;

    public float BaseDamage => baseDamage;
    public float HeadshotMultiplier => headshotMultiplier;

    public int MagazineSize => magazineSize;
    public int MaxReserveAmmo => maxReserveAmmo;
    public float ReloadTime => reloadTime;

    public float EquipTime => equipTime;
    public Vector2 Recoil => recoil;
    public float AimMovementMultiplier => aimMovementMultiplier;
    public bool CanDualWield => canDualWield;
    public float SpreadAngle => spreadAngle;
    public Vector3 AimPosition => aimPosition;
    public float AimFovMultiplier => aimFovMultiplier;
    public bool UseScope => useScope;

    /// <summary>Devuelve la direccion con un desvio al azar de hasta spreadAngle grados.</summary>
    public Vector3 GetSpreadDirection(Vector3 direction)
    {
        if (spreadAngle <= 0f)
            return direction;

        float x = Random.Range(-spreadAngle, spreadAngle);
        float y = Random.Range(-spreadAngle, spreadAngle);
        Quaternion deviation = Quaternion.Euler(x, y, 0f);

        return (Quaternion.LookRotation(direction) * deviation * Vector3.forward).normalized;
    }

    public GameObject Prefab => prefab;
    public float PickupScale => pickupScale;
    public Vector3 FirstPersonPosition => firstPersonPosition;
    public Vector3 RightHandOffset => rightHandOffset;
    public Vector3 LeftHandOffset => leftHandOffset;
    public Transform MuzzlePoint => muzzlePoint;
    public GunAnimationSet Animations => animations;
    public GunAudioSet Audio => audio;
    public GunEffectSet Effects => effects;

    // Todas las armas tienen que estar en la carpeta Resources/Guns.
    // Asi, cuando por red llega el nombre de un arma, la podemos encontrar.
    private static GunDefinition[] allGuns;

    public static GunDefinition FindByName(string nameToFind)
    {
        if (allGuns == null)
            allGuns = Resources.LoadAll<GunDefinition>("Guns");

        for (int i = 0; i < allGuns.Length; i++)
        {
            if (allGuns[i].GunName == nameToFind)
                return allGuns[i];
        }

        return null;
    }
}
