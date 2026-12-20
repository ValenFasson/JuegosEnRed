using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Shooter.Rounds;
using Hashtable = ExitGames.Client.Photon.Hashtable;
using UnityEngine.Localization.Settings;

[DisallowMultipleComponent]
[RequireComponent(typeof(PhotonView), typeof(SphereCollider))]
public class PowerUpPickup : MonoBehaviourPunCallbacks, IPunInstantiateMagicCallback
{
    [SerializeField] private PowerUpType type;
    [SerializeField] private GunDefinition gun;
    [SerializeField] private Transform weaponDisplay;
    [SerializeField] private float speedMultiplier = 1.5f;
    [SerializeField] private float healingAmount = 25f;
    [SerializeField] private float damageMultiplier = 2f;
    [SerializeField] private float duration = 10f;
    [SerializeField] private float respawnSeconds = 15f;
    [SerializeField] private float collectionDistance = 2.5f;

    private Collider triggerCollider;
    private Renderer[] visuals;
    private WeaponNameTag nameTag;
    private double availableAt;
    private double nextRequestAt;
    private int revision;
    private bool visible = true;
    private bool spawningEnabled = true;
    private PowerUpSpawner spawner;
    private int pendingPrefabIndex = -1;
    private static readonly List<PowerUpPickup> activePickups = new List<PowerUpPickup>();

    public PowerUpType Type => type;
    public GunDefinition Gun => gun;
    public bool IsWeapon => gun != null;
    public int PrefabIndex { get; private set; } = -1;
    public int ReservedPrefabIndex => pendingPrefabIndex >= 0 ? pendingPrefabIndex : PrefabIndex;
    public int SpawnPointIndex { get; private set; } = -1;
    public bool IsAvailable => PowerUpSpawner.IsFPSScene(gameObject.scene) && spawningEnabled && NetworkPlayerStats.CurrentTime >= availableAt;
    private string StateKey => $"powerups.pickup.{RoundCombatContext.MatchIndex}.{photonView.ViewID}";
    private float Amount => type == PowerUpType.Speed ? speedMultiplier : type == PowerUpType.Healing ? healingAmount : damageMultiplier;

    public string DisplayName
    {
        get
        {
            if (gun != null)
                return gun.DisplayName;

            string key = type switch
            {
                PowerUpType.Healing => "PowerUpHeal",
                PowerUpType.Speed => "PowerUpSpeed",
                _ => "PowerUpDamage"
            };

            return LocalizationSettings.StringDatabase
                .GetLocalizedString("UI", key);
        }
    }

    private void Awake()
    {
        triggerCollider = GetComponent<SphereCollider>();
        BuildVisuals();
        triggerCollider.isTrigger = true;
        SetVisible(IsAvailable);
    }

    private void BuildVisuals()
    {
        GameObject visualPrefab = gun != null ? gun.Prefab : null;
        if (visualPrefab != null)
        {
            Transform pivot = transform;
            if (weaponDisplay != null)
            {
                Transform display = Instantiate(weaponDisplay, transform, false);
                pivot = display.Find("FloatingSymbol");
                if (!TryGetComponent(out PowerUpPresentation presentation))
                    presentation = gameObject.AddComponent<PowerUpPresentation>();
                presentation.SetFloatingSymbol(pivot);
            }

            GameObject model = Instantiate(visualPrefab, pivot);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale *= gun.PickupScale;

            // El origen de cada arma está en la empuñadura. Girar sobre su centro visual.
            Renderer[] parts = model.GetComponentsInChildren<Renderer>(true);
            if (parts.Length > 0)
            {
                Bounds bounds = parts[0].bounds;
                for (int i = 1; i < parts.Length; i++)
                    bounds.Encapsulate(parts[i].bounds);
                model.transform.position += pivot.position - bounds.center;
            }
            foreach (Collider modelCollider in model.GetComponentsInChildren<Collider>(true))
                modelCollider.enabled = false;
            foreach (Rigidbody modelBody in model.GetComponentsInChildren<Rigidbody>(true))
            {
                modelBody.isKinematic = true;
                modelBody.useGravity = false;
            }
            nameTag = WeaponNameTag.Create(transform, gun);
        }
        visuals = GetComponentsInChildren<Renderer>(true);
    }

    private void ApplyPendingPrefab()
    {
        if (spawner == null || pendingPrefabIndex < 0 || pendingPrefabIndex == PrefabIndex || NetworkPlayerStats.CurrentTime < availableAt) return;
        PowerUpPickup prefab = spawner.GetPrefab(pendingPrefabIndex);
        if (prefab == null || prefab.IsWeapon != IsWeapon) return;

        // Cambiar solo definición y presentación; conservar PhotonView y estado de recogida.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform old = transform.GetChild(i);
            old.gameObject.SetActive(false);
            old.SetParent(null);
            Destroy(old.gameObject);
        }
        type = prefab.type; gun = prefab.gun;
        weaponDisplay = prefab.weaponDisplay;
        speedMultiplier = prefab.speedMultiplier; healingAmount = prefab.healingAmount;
        damageMultiplier = prefab.damageMultiplier; duration = prefab.duration;
        respawnSeconds = prefab.respawnSeconds; collectionDistance = prefab.collectionDistance;
        SphereCollider sourceCollider = prefab.GetComponent<SphereCollider>();
        SphereCollider collider = (SphereCollider)triggerCollider;
        collider.radius = sourceCollider.radius;
        collider.center = sourceCollider.center;
        foreach (Transform child in prefab.transform)
        {
            GameObject visual = Instantiate(child.gameObject, transform, false);
            visual.name = child.name;
        }
        BuildVisuals();
        PowerUpPresentation source = prefab.GetComponent<PowerUpPresentation>();
        if (source != null)
        {
            PowerUpPresentation presentation = GetComponent<PowerUpPresentation>();
            if (presentation == null) presentation = gameObject.AddComponent<PowerUpPresentation>();
            presentation.ConfigureFrom(source, transform.Find("PowerUpVisual/FloatingSymbol"));
        }
        PrefabIndex = pendingPrefabIndex;
        // Los renderers recién creados tienen que reflejar también el cierre de una ronda.
        visible = !IsAvailable;
        SetVisible(IsAvailable);
    }

    private void Start()
    {
        ReadRoomState();
    }

    public override void OnEnable()
    {
        base.OnEnable();
        if (!activePickups.Contains(this)) activePickups.Add(this);
    }

    public override void OnDisable()
    {
        activePickups.Remove(this);
        base.OnDisable();
    }

    public bool CanCollect(NetworkPlayerStats player)
    {
        ApplyPendingPrefab();
        return isActiveAndEnabled && IsAvailable && player != null && player.IsAlive &&
            RoundCombatContext.CanPlay(player.photonView.OwnerActorNr) &&
            player.gameObject.scene == gameObject.scene &&
            (player.transform.position - transform.position).sqrMagnitude <= collectionDistance * collectionDistance &&
            HasLineOfSight(player.transform, transform);
    }

    public static PowerUpPickup FindNearest(NetworkPlayerStats player)
    {
        PowerUpPickup nearest = null;
        float bestDistance = float.PositiveInfinity;
        foreach (PowerUpPickup pickup in activePickups)
        {
            if (pickup == null || !pickup.CanCollect(player)) continue;
            float distance = (player.transform.position - pickup.transform.position).sqrMagnitude;
            if (distance >= bestDistance) continue;
            nearest = pickup;
            bestDistance = distance;
        }
        return nearest;
    }

    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        object[] data = photonView.InstantiationData;
        if (data == null || data.Length != 3 || !(data[0] is int spawnerId) ||
            !(data[1] is int slot) || !(data[2] is int point))
        {
            return;
        }

        PhotonView view = PhotonView.Find(spawnerId);
        PowerUpSpawner source = view != null ? view.GetComponent<PowerUpSpawner>() : null;
        if (source != null)
            BindSpawner(source, slot, point);
    }

    public void BindSpawner(PowerUpSpawner source, int slot, int point)
    {
        spawner = source;
        if (PrefabIndex < 0) PrefabIndex = source.FindPrefabIndex(this);
        SpawnPointIndex = point;
        source.Register(this, slot);
        ApplyPendingPrefab();
    }

    public void SetSpawningEnabled(bool value)
    {
        spawningEnabled = value;
        SetVisible(IsAvailable);
    }

    private void Update()
    {
        ApplyPendingPrefab();
        SetVisible(IsAvailable);
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        ReadRoomState();
        nextRequestAt = 0d;
    }

    public override void OnRoomPropertiesUpdate(Hashtable changedProperties)
    {
        if (changedProperties.TryGetValue(StateKey, out object data))
            ReadState(data);
    }

    public void ResetForRound()
    {
        ResetPickupForRound();
    }

    public bool ResetPickupForRound()
    {
        if (!PowerUpSpawner.IsFPSScene(gameObject.scene)) return false;
        if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
            return false;

        int nextRevision = revision + 1;
        int nextPrefab = spawner != null ? spawner.ChooseNextPrefab(this) : -1;
        int nextPoint = spawner != null ? spawner.ChooseNextPoint(this) : SpawnPointIndex;
        Vector3 position = nextPoint >= 0 && spawner != null ? spawner.GetSpawnPosition(nextPoint) : transform.position;
        if (PhotonNetwork.InRoom && !RoundCombatContext.WriteState(
                new Hashtable { { StateKey, new object[] { nextRevision, 0d, position, nextPoint, nextPrefab,
                    RoundCombatContext.MatchIndex, RoundCombatContext.Number } } }))
        {
            return false;
        }

        revision = nextRevision;
        availableAt = nextRequestAt = 0d;
        pendingPrefabIndex = nextPrefab;
        SpawnPointIndex = nextPoint;
        transform.position = position;
        ApplyPendingPrefab();
        SetVisible(IsAvailable);
        return true;
    }

    public void RequestCollection(NetworkPlayerStats player)
    {
        double now = NetworkPlayerStats.CurrentTime;
        if (!CanCollect(player) || now < nextRequestAt ||
            (PhotonNetwork.InRoom && !player.photonView.IsMine))
        {
            return;
        }

        nextRequestAt = now + 0.5d;
        if (!PhotonNetwork.InRoom)
            TryCollect(player);
        else if (photonView.ViewID != 0)
            photonView.RPC(nameof(RpcRequestCollection), RpcTarget.MasterClient, player.photonView.ViewID,
                RoundCombatContext.MatchIndex, RoundCombatContext.Number, revision);
    }

    [PunRPC]
    private void RpcRequestCollection(int playerViewId, int match, int round, int pickupRevision, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || pickupRevision != revision ||
            !RoundCombatContext.Accepts(match, round, info.Sender.ActorNumber))
            return;

        PhotonView playerView = PhotonView.Find(playerViewId);
        if (playerView == null || playerView.Owner != info.Sender)
            return;

        NetworkPlayerStats player = playerView.GetComponent<NetworkPlayerStats>();
        if (player != null)
            TryCollect(player);
    }

    private void TryCollect(NetworkPlayerStats player)
    {
        if (!CanCollect(player))
        {
            return;
        }

        double nextAvailableAt = respawnSeconds > 0f
            ? NetworkPlayerStats.CurrentTime + respawnSeconds
            : double.MaxValue;
        int nextRevision = revision + 1;
        int nextPoint = spawner != null ? spawner.ChooseNextPoint(this) : -1;
        Vector3 nextPosition = nextPoint >= 0 ? spawner.GetSpawnPosition(nextPoint) : transform.position;
        int nextPrefab = spawner != null ? spawner.ChooseNextPrefab(this) : -1;
        Hashtable changes = new Hashtable
        {
            { StateKey, new object[] { nextRevision, nextAvailableAt, nextPosition, nextPoint, nextPrefab,
                RoundCombatContext.MatchIndex, RoundCombatContext.Number } }
        };

        PlayerInventory inventory = gun != null ? player.GetComponent<PlayerInventory>() : null;
        bool applied = gun != null ? inventory != null && inventory.TryCollectMapGun(gun, changes)
            : player.TryApplyPowerUp(type, Amount, duration, changes);
        if (!applied)
            return;

        // Una sola escritura publica tanto el efecto como el consumo del objeto.
        revision = nextRevision;
        availableAt = nextAvailableAt;
        pendingPrefabIndex = nextPrefab;
        SpawnPointIndex = nextPoint;
        SetVisible(false);
        transform.position = nextPosition;
    }

    private void ReadRoomState()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                StateKey, out object data))
        {
            ReadState(data);
        }
    }

    private void ReadState(object data)
    {
        if (!(data is object[] values) || (values.Length != 2 && values.Length != 4 && values.Length != 5 && values.Length != 7) || !(values[0] is int incomingRevision) || incomingRevision < revision || !(values[1] is double incomingAvailableAt) || double.IsNaN(incomingAvailableAt) || double.IsInfinity(incomingAvailableAt))
        {
            return;
        }

        if (values.Length == 7 && (!(values[5] is int match) || !(values[6] is int round) ||
            match != RoundCombatContext.MatchIndex || round != RoundCombatContext.Number)) return;
        revision = incomingRevision;
        availableAt = incomingAvailableAt;
        pendingPrefabIndex = values.Length >= 5 && values[4] is int index ? index : -1;
        if (values.Length >= 4 && values[2] is Vector3 position && values[3] is int point && !float.IsNaN(position.x) && !float.IsInfinity(position.x) && !float.IsNaN(position.y) && !float.IsInfinity(position.y) && !float.IsNaN(position.z) && !float.IsInfinity(position.z))
        {
            transform.position = position;
            SpawnPointIndex = point;
        }
        ApplyPendingPrefab();
        SetVisible(IsAvailable);
    }

    private void SetVisible(bool value)
    {
        if (visible == value)
            return;

        visible = value;
        triggerCollider.enabled = value;
        if (nameTag != null) nameTag.gameObject.SetActive(value);
        foreach (Renderer visual in visuals)
            visual.enabled = value;
    }

    public static bool HasLineOfSight(Transform player, Transform pickup)
    {
        Vector3 origin = player.position + Vector3.up * (1.4f * player.lossyScale.y);
        Vector3 delta = pickup.position + Vector3.up * 0.2f - origin;
        foreach (RaycastHit hit in Physics.RaycastAll(origin, delta.normalized, delta.magnitude,
            ~PlayerRagdoll.Mask, QueryTriggerInteraction.Ignore))
        {
            Transform item = hit.collider.transform;
            if (item == player || item.IsChildOf(player) || item == pickup || item.IsChildOf(pickup)) continue;
            return false;
        }
        return true;
    }
}
