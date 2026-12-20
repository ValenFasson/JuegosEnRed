using Photon.Pun;
using UnityEngine;
using Photon.Realtime;
using Shooter.Rounds;

/// <summary>
/// Un arma tirada en el piso que se puede agarrar con F.
///
/// En red es un "room object": lo crea y lo controla el Master Client
/// (asi no desaparece si se va el jugador que la solto).
/// Al crearla se le pasa: nombre del arma, balas en el cargador, balas de reserva
/// y la velocidad con la que sale tirada.
///
/// El prefab tiene que estar en Resources (Resources/WeaponPickup.prefab).
/// </summary>
[RequireComponent(typeof(PhotonView))]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public class WeaponPickup : MonoBehaviourPunCallbacks, IPunInstantiateMagicCallback
{
    private const string PrefabName = "WeaponPickup";

    private GunDefinition gun;
    private int magazineAmmo;
    private int reserveAmmo;
    private bool taken;
    private int spawnMatch;
    private int spawnRound;

    public GunDefinition Gun { get { return gun; } }
    public int MagazineAmmo { get { return magazineAmmo; } }
    public int ReserveAmmo { get { return reserveAmmo; } }
    public bool IsTaken { get { return taken; } }

    /// <summary>
    /// Crea un arma en el piso. En red solo lo puede llamar el Master Client.
    /// Si magazine o reserve son -1, el arma viene llena.
    /// </summary>
    public static void Spawn(GunDefinition gunToSpawn, int magazine, int reserve,
        Vector3 position, Vector3 throwVelocity)
    {
        if (gunToSpawn == null || (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)) return;
        Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 90f);
        object[] data = new object[] { gunToSpawn.GunName, magazine, reserve, throwVelocity,
            RoundCombatContext.MatchIndex, RoundCombatContext.Number };

        if (PhotonNetwork.InRoom)
        {
            PhotonNetwork.InstantiateRoomObject(PrefabName, position, rotation, 0, data);
            return;
        }

        // Sin conexion: se crea normal.
        WeaponPickup prefab = Resources.Load<WeaponPickup>(PrefabName);
        if (prefab == null) { Debug.LogError("Falta Resources/WeaponPickup.prefab."); return; }
        WeaponPickup pickup = Instantiate(prefab, position, rotation);
        pickup.spawnMatch = RoundCombatContext.MatchIndex;
        pickup.spawnRound = RoundCombatContext.Number;
        pickup.Setup(gunToSpawn, magazine, reserve, throwVelocity);
    }

    /// <summary>Photon llama a esto en todos los clientes cuando se crea el objeto.</summary>
    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        object[] data = info.photonView.InstantiationData;
        if (data == null || data.Length != 6 || !(data[0] is string) || !(data[1] is int) ||
            !(data[2] is int) || !(data[3] is Vector3) || !(data[4] is int match) || !(data[5] is int round)) return;
        spawnMatch = match;
        spawnRound = round;

        GunDefinition gunFromData = GunDefinition.FindByName((string)data[0]);
        int magazine = (int)data[1];
        int reserve = (int)data[2];
        Vector3 throwVelocity = (Vector3)data[3];

        Setup(gunFromData, magazine, reserve, throwVelocity);
    }

    private void Setup(GunDefinition gunToShow, int magazine, int reserve, Vector3 throwVelocity)
    {
        gun = gunToShow;
        if (gun == null)
        {
            Debug.LogError("WeaponPickup: no se encontro el arma. ¿Esta en Resources/Guns?", this);
            return;
        }

        magazineAmmo = magazine < 0 ? gun.MagazineSize : magazine;
        reserveAmmo = reserve < 0 ? gun.MaxReserveAmmo : reserve;

        CreateVisual();

        // La fisica la calcula solo el dueño (el Master Client). Los demas solo copian la posicion.
        Rigidbody body = GetComponent<Rigidbody>();
        bool simulatesPhysics = !PhotonNetwork.InRoom || photonView.IsMine;
        body.isKinematic = !simulatesPhysics;

        if (simulatesPhysics)
        {
            body.linearVelocity = throwVelocity;
            body.angularVelocity = Random.insideUnitSphere * 5f;
        }
    }

    /// <summary>Pone el modelo del arma adentro y ajusta el collider a su tamaño.</summary>
    private void CreateVisual()
    {
        if (gun.Prefab == null)
            return;

        Quaternion savedRotation = transform.rotation;
        transform.rotation = Quaternion.identity;

        GameObject visual = Instantiate(gun.Prefab, transform);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale *= gun.PickupScale;

        // Medimos el modelo para que el collider tenga su tamaño.
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);

            BoxCollider box = GetComponent<BoxCollider>();
            box.center = transform.InverseTransformPoint(bounds.center);
            box.size = bounds.size;
        }

        // Si el modelo trae sus propios colliders, los sacamos (ya tenemos el BoxCollider).
        Collider[] modelColliders = visual.GetComponentsInChildren<Collider>();
        for (int i = 0; i < modelColliders.Length; i++)
            Destroy(modelColliders[i]);

        transform.rotation = savedRotation;
        WeaponNameTag.Create(transform, gun.GunName, GetComponent<BoxCollider>());
    }

    /// <summary>Lo llama el Master Client cuando alguien la agarra.</summary>
    public void Remove()
    {
        if (taken || (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient))
            return;

        taken = true;

        if (PhotonNetwork.InRoom)
            PhotonNetwork.Destroy(gameObject);
        else
            Destroy(gameObject);
    }

    public bool CanCollect(Transform player, float distance)
    {
        return !taken && gun != null && player != null && player.gameObject.scene == gameObject.scene &&
            (!PhotonNetwork.InRoom || (spawnMatch == RoundCombatContext.MatchIndex && spawnRound == RoundCombatContext.Number)) &&
            (player.position - transform.position).sqrMagnitude <= distance * distance &&
            PowerUpPickup.HasLineOfSight(player, transform);
    }

    public override void OnMasterClientSwitched(Player master)
    {
        Rigidbody body = GetComponent<Rigidbody>();
        body.isKinematic = !photonView.IsMine;
    }
}
