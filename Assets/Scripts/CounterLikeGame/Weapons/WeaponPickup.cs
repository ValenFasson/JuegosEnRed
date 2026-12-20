using System.Collections.Generic;
using Unity.Profiling;
using Photon.Pun;
using UnityEngine;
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
public class WeaponPickup : MonoBehaviourPunCallbacks, IPunInstantiateMagicCallback, IOnPhotonViewPreNetDestroy, IPunObservable
{
    private const string PrefabName = "WeaponPickup";

    private static readonly ProfilerMarker SpawnMarker = new("WeaponPickup.Spawn");
    private static readonly ProfilerMarker BuildMarker = new("WeaponPickup.BuildVisual");
    private static readonly ProfilerMarker SetupMarker = new("WeaponPickup.Setup");
    private static readonly Dictionary<GunDefinition, Stack<Visual>> pool = new();
    private Visual visual;
    private Rigidbody body;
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
        using var sample = SpawnMarker.Auto();
        Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 90f);
        object[] data = new object[] { gunToSpawn.GunName, magazine, reserve, throwVelocity,
            RoundCombatContext.MatchIndex, RoundCombatContext.Number };

        if (PhotonNetwork.InRoom)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            double started = Time.realtimeSinceStartupAsDouble;
            GameObject instance = PhotonNetwork.InstantiateRoomObject(PrefabName, position, rotation, 0, data);
            if (instance != null && instance.TryGetComponent(out WeaponPickup drop))
                drop.spawnMs = (Time.realtimeSinceStartupAsDouble - started) * 1000d;
#else
            PhotonNetwork.InstantiateRoomObject(PrefabName, position, rotation, 0, data);
#endif
            return;
        }

        // Sin conexion: se crea normal.
        WeaponPickup prefab = Resources.Load<WeaponPickup>(PrefabName);
        if (prefab == null) { Debug.LogError("Falta Resources/WeaponPickup.prefab."); return; }
        WeaponPickup pickup = Instantiate(prefab, position, rotation);
        pickup.gameObject.SetActive(true);
        pickup.spawnMatch = RoundCombatContext.MatchIndex;
        pickup.spawnRound = RoundCombatContext.Number;
        pickup.Setup(gunToSpawn, magazine, reserve, throwVelocity);
    }

    /// <summary>Photon llama a esto en todos los clientes cuando se crea el objeto.</summary>
    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        double started = Time.realtimeSinceStartupAsDouble;
#endif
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (gun != null) StartCoroutine(CheckDropFrame((Time.realtimeSinceStartupAsDouble - started) * 1000d));
#endif
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private double spawnMs;

    private System.Collections.IEnumerator CheckDropFrame(double setupMs)
    {
        int frame = Time.frameCount;
        float peakMs = Time.unscaledDeltaTime * 1000f;
        int peakFrame = frame - 1;
        float until = Time.unscaledTime + 1f;
        do
        {
            yield return null;
            float ms = Time.unscaledDeltaTime * 1000f;
            if (ms <= peakMs) continue;
            peakMs = ms;
            peakFrame = Time.frameCount - 1;
        } while (Time.unscaledTime < until && !body.IsSleeping());
        if (peakMs < 25f) yield break;
        string timing = spawnMs > 0 ? $"master spawn={spawnMs:F2}ms" : "remote";
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this,
            "[WeaponDrop] {0} drop={1} peakFrame={2} peak={3:F2}ms setup={4:F2}ms {5}",
            gun.GunName, frame, peakFrame, peakMs, setupMs, timing);
    }
#endif

    private void Setup(GunDefinition gunToShow, int magazine, int reserve, Vector3 throwVelocity)
    {
        using var sample = SetupMarker.Auto();
        gun = gunToShow;
        if (gun == null)
        {
            Debug.LogError("WeaponPickup: no se encontro el arma. ¿Esta en Resources/Guns?", this);
            return;
        }

        magazineAmmo = magazine < 0 ? gun.MagazineSize : magazine;
        reserveAmmo = reserve < 0 ? gun.MaxReserveAmmo : reserve;

        if (gun.Prefab != null)
        {
            Stack<Visual> available = GetPool(gun);
            visual = available.Count > 0 ? available.Pop() : new Visual(gun);
            BoxCollider box = GetComponent<BoxCollider>();
            box.center = visual.Bounds.center;
            box.size = visual.Bounds.size;
            visual.Root.transform.SetParent(transform, false);
            visual.Tag.BindDroppedWeapon(box);
            visual.Root.SetActive(true);
            if (PhotonNetwork.InRoom) photonView.AddCallbackTarget(this);
        }

        // Todos arrancan en el mismo paso físico, sin esperar el primer paquete.
        body = GetComponent<Rigidbody>();
        body.excludeLayers |= PlayerRagdoll.Mask;
        body.isKinematic = false;
        body.linearVelocity = throwVelocity;
        body.angularVelocity = transform.rotation * new Vector3(2f, 3f, 1f);
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(body.position);
            stream.SendNext(body.rotation);
            stream.SendNext(body.linearVelocity);
            stream.SendNext(body.angularVelocity);
            stream.SendNext(body.IsSleeping());
            return;
        }

        Vector3 position = (Vector3)stream.ReceiveNext();
        Quaternion rotation = (Quaternion)stream.ReceiveNext();
        Vector3 velocity = (Vector3)stream.ReceiveNext();
        Vector3 spin = (Vector3)stream.ReceiveNext();
        bool settled = (bool)stream.ReceiveNext();
        if (body == null || info.Sender != PhotonNetwork.MasterClient) return;

        if (settled)
        {
            // Evitar que un rebote distinto deje dos posiciones de recogida.
            body.position = position;
            body.rotation = rotation;
            body.Sleep();
            return;
        }

        // La réplica ya avanzó desde que llegó el evento de creación. Sólo
        // corregimos desvíos, sin interrumpir la interpolación en cada paquete.
        Vector3 error = position - body.position;
        if (error.sqrMagnitude > 1f)
        {
            // Entrada tardía o trayectorias distintas después de una colisión.
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
            return;
        }

        if (error.sqrMagnitude > 0.0025f || (velocity - body.linearVelocity).sqrMagnitude > 1f)
            body.linearVelocity = velocity + Vector3.ClampMagnitude(error * 6f, 2f);

        Quaternion delta = rotation * Quaternion.Inverse(body.rotation);
        delta.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        if (Mathf.Abs(angle) > 5f || (spin - body.angularVelocity).sqrMagnitude > 1f)
            body.angularVelocity = spin + axis * Mathf.Clamp(angle * Mathf.Deg2Rad * 6f, -4f, 4f);
    }

    // Sólo se reutiliza la presentación local. Photon sigue gestionando la identidad
    // de cada objeto de sala, su propietario y su destrucción en todos los clientes.
    private sealed class Visual
    {
        public readonly GameObject Root;
        public readonly WeaponNameTag Tag;
        public readonly Bounds Bounds;

        public Visual(GunDefinition definition)
        {
            using var sample = BuildMarker.Auto();
            Root = new GameObject("Dropped " + definition.GunName);
            GameObject model = Instantiate(definition.Prefab, Root.transform);
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.transform.localScale *= definition.PickupScale;
            foreach (Collider part in model.GetComponentsInChildren<Collider>(true))
                part.enabled = false;

            // Sin padre y sin rotación, los límites del modelo ya están en el
            // espacio local del futuro collider. No se toca el Rigidbody de red.
            Renderer[] parts = model.GetComponentsInChildren<Renderer>();
            Bounds bounds = parts.Length > 0 ? parts[0].bounds : new Bounds(Vector3.zero, Vector3.one);
            for (int i = 1; i < parts.Length; i++) bounds.Encapsulate(parts[i].bounds);
            Bounds = bounds;
            Tag = WeaponNameTag.Create(Root.transform, definition.GunName);
            Root.SetActive(false);
        }
    }

    private static Stack<Visual> GetPool(GunDefinition definition)
    {
        if (!pool.TryGetValue(definition, out Stack<Visual> available))
            pool[definition] = available = new Stack<Visual>();
        // Al cambiar de mapa Unity destruye también los modelos inactivos.
        while (available.Count > 0 && available.Peek().Root == null) available.Pop();
        return available;
    }

    internal static void Prewarm(GunDefinition definition)
    {
        if (definition.Prefab == null) return;
        if (PhotonNetwork.PrefabPool is DefaultPool pun && !pun.ResourceCache.ContainsKey(PrefabName))
        {
            GameObject prefab = Resources.Load<GameObject>(PrefabName);
            if (prefab != null) pun.ResourceCache.Add(PrefabName, prefab);
        }
        Stack<Visual> available = GetPool(definition);
        int count = definition.CanDualWield ? 2 : 1;
        while (available.Count < count) available.Push(new Visual(definition));
    }

    public void OnPreNetDestroy(PhotonView rootView) => ReleaseVisual();

    private void ReleaseVisual()
    {
        if (visual == null) return;
        visual.Root.SetActive(false);
        visual.Root.transform.SetParent(null, false);
        visual.Tag.BindDroppedWeapon(null);
        GetPool(gun).Push(visual);
        visual = null;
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
        {
            ReleaseVisual();
            Destroy(gameObject);
        }
    }

    public bool CanCollect(Transform player, float distance)
    {
        return !taken && gun != null && player != null && player.gameObject.scene == gameObject.scene &&
            (!PhotonNetwork.InRoom || (spawnMatch == RoundCombatContext.MatchIndex && spawnRound == RoundCombatContext.Number)) &&
            (player.position - transform.position).sqrMagnitude <= distance * distance &&
            PowerUpPickup.HasLineOfSight(player, transform);
    }
}
