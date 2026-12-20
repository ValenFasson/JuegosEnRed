using Photon.Pun;
using Photon.Realtime;
using Shooter.Rounds;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// <summary>El Master valida recogidas y publica equipo y consumo en una sola escritura.</summary>
[RequireComponent(typeof(PhotonView))]
public class PlayerInventory : MonoBehaviourPunCallbacks
{
    [SerializeField] private float maxPickupDistance = 4f;
    [SerializeField] private float throwSpeed = 6f;

    private PlayerWeaponController weapon;
    private GunCombatAuthority authority;
    private PlayerHealth health;
    private int revision;
    private int stateMatch = -1;
    private int stateRound = -1;

    private string StateKey => $"inventory.{RoundCombatContext.MatchIndex}.{RoundCombatContext.Number}.{photonView.ViewID}";
    public int EquipmentRevision => revision;
    public bool HasRoundState => stateMatch == RoundCombatContext.MatchIndex && stateRound == RoundCombatContext.Number;
    private bool IsAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;
    private bool CanAct => IsAuthority && weapon != null && authority != null &&
        (health == null || !health.IsDead) && RoundCombatContext.CanPlay(photonView.OwnerActorNr);

    private void Awake()
    {
        weapon = GetComponent<PlayerWeaponController>();
        authority = GetComponent<GunCombatAuthority>();
        health = GetComponent<PlayerHealth>();
    }

    private void Start() => ReadRoomState();

    public void RequestPickup(WeaponPickup pickup)
    {
        if (pickup == null || (PhotonNetwork.InRoom && !photonView.IsMine)) return;
        if (!PhotonNetwork.InRoom) ServerPickup(pickup);
        else photonView.RPC(nameof(RpcRequestPickup), RpcTarget.MasterClient, pickup.photonView.ViewID,
            RoundCombatContext.MatchIndex, RoundCombatContext.Number, revision);
    }

    public void RequestDrop(Vector3 position, Vector3 direction)
    {
        if (PhotonNetwork.InRoom && !photonView.IsMine) return;
        if (IsAuthority)
        {
            ServerDropOne(position, direction);
            return;
        }
        if (weapon.CurrentGun == null || weapon.IsReleasing) return;
        weapon.BeginRelease();
        photonView.RPC(nameof(RpcRequestDrop), RpcTarget.MasterClient, position, direction,
            RoundCombatContext.MatchIndex, RoundCombatContext.Number, revision);
        PhotonNetwork.SendAllOutgoingCommands();
    }

    [PunRPC]
    private void RpcRequestPickup(int pickupViewId, int match, int round, int equipment, PhotonMessageInfo info)
    {
        if (!Accepts(info.Sender, match, round, equipment)) return;
        PhotonView view = PhotonView.Find(pickupViewId);
        if (view != null) ServerPickup(view.GetComponent<WeaponPickup>());
    }

    [PunRPC]
    private void RpcRequestDrop(Vector3 position, Vector3 direction, int match, int round, int equipment, PhotonMessageInfo info)
    {
        if (Accepts(info.Sender, match, round, equipment)) ServerDropOne(position, direction);
    }

    private bool Accepts(Player sender, int match, int round, int equipment)
    {
        return CanAct && sender != null && photonView.Owner == sender && equipment == revision &&
            RoundCombatContext.Accepts(match, round, sender.ActorNumber);
    }

    private void ServerPickup(WeaponPickup pickup)
    {
        if (!CanAct || pickup == null || !pickup.CanCollect(transform, maxPickupDistance)) return;
        if (TryCollectGun(pickup.Gun, pickup.MagazineAmmo, pickup.ReserveAmmo, null)) pickup.Remove();
    }

    public bool TryCollectMapGun(GunDefinition gun, Hashtable consumption)
    {
        return gun != null && TryCollectGun(gun, gun.MagazineSize, gun.MaxReserveAmmo, consumption);
    }

    private bool TryCollectGun(GunDefinition gun, int magazine, int reserve, Hashtable consumption)
    {
        if (!CanAct || gun == null) return false;
        GunDefinition previous = weapon.CurrentGun;
        bool wasDual = weapon.IsDual;
        int oldMagazine = 0;
        int oldReserve = 0;
        if (previous != null) authority.GetAmmo(previous, out oldMagazine, out oldReserve);
        bool dual = previous == gun && gun.CanDualWield && !wasDual;
        if (previous == gun && !dual) return false;
        if (dual)
        {
            magazine += oldMagazine;
            reserve += oldReserve;
        }
        if (!Commit(gun, dual, magazine, reserve, consumption)) return false;
        if (previous != null && previous != gun)
        {
            Vector3 position = transform.position + Vector3.up * (1.5f * transform.lossyScale.y);
            if (wasDual)
            {
                ThrowGun(previous, oldMagazine / 2, oldReserve / 2, position, transform.forward);
                ThrowGun(previous, oldMagazine - oldMagazine / 2, oldReserve - oldReserve / 2, position, -transform.right);
            }
            else ThrowGun(previous, oldMagazine, oldReserve, position, transform.forward);
        }
        return true;
    }

    private void ServerDropOne(Vector3 position, Vector3 direction)
    {
        if (!CanAct || weapon.CurrentGun == null || !IsFinite(position) || !IsFinite(direction) ||
            direction.sqrMagnitude < 0.01f) return;
        GunDefinition current = weapon.CurrentGun;
        if (Vector3.Distance(position, transform.position) > maxPickupDistance)
            position = transform.position + Vector3.up * (1.5f * transform.lossyScale.y);
        authority.GetAmmo(current, out int magazine, out int reserve);
        bool dual = weapon.IsDual;
        int droppedMagazine = dual ? magazine / 2 : magazine;
        int droppedReserve = dual ? reserve / 2 : reserve;
        if (!Commit(dual ? current : null, false, magazine - droppedMagazine, reserve - droppedReserve)) return;
        ThrowGun(current, droppedMagazine, droppedReserve, position, direction.normalized);
        if (PhotonNetwork.InRoom) PhotonNetwork.SendAllOutgoingCommands();
    }

    private void ThrowGun(GunDefinition gun, int magazine, int reserve, Vector3 position, Vector3 direction)
    {
        WeaponPickup.Spawn(gun, magazine, reserve, position + direction.normalized * 0.6f,
            direction.normalized * throwSpeed + Vector3.up * 2f);
    }

    public void DropOnDeath()
    {
        if (!PhotonNetwork.IsMasterClient || !RoundCombatContext.Enabled ||
            RoundCombatContext.Phase != RoundPhase.Playing || !HasRoundState ||
            weapon.CurrentGun == null) return;

        GunDefinition gun = weapon.CurrentGun;
        bool dual = weapon.IsDual;
        authority.GetAmmo(gun, out int magazine, out int reserve);
        // Vaciar primero evita que otro aviso de muerte vuelva a soltar el equipo.
        if (!Commit(null, false, 0, 0)) return;

        Vector3 position = transform.position + Vector3.up * (1.5f * transform.lossyScale.y);
        Vector3 side = transform.right * 0.35f;
        if (dual)
        {
            int leftMagazine = magazine / 2;
            int leftReserve = reserve / 2;
            WeaponPickup.Spawn(gun, leftMagazine, leftReserve, position - side, -transform.right);
            magazine -= leftMagazine;
            reserve -= leftReserve;
            position += side;
        }
        WeaponPickup.Spawn(gun, magazine, reserve, position, dual ? transform.right : Vector3.zero);
    }

    public bool ResetForRound()
    {
        if (!IsAuthority || weapon == null || authority == null) return false;
        if (HasRoundState) return true;

        // Sólo se hereda equipo de la ronda inmediatamente anterior de esta partida.
        if (PhotonNetwork.InRoom && stateMatch == RoundCombatContext.MatchIndex &&
            stateRound == RoundCombatContext.Number - 1 && weapon.CurrentGun != null &&
            !RoundCombatContext.IsEliminated(photonView.OwnerActorNr, stateMatch, stateRound))
        {
            authority.GetPreviousRoundAmmo(weapon.CurrentGun, out int magazine, out int reserve);
            return Commit(weapon.CurrentGun, weapon.IsDual, magazine, reserve);
        }

        GunDefinition gun = weapon.StartingGun;
        return Commit(gun, false, gun != null ? gun.MagazineSize : 0, gun != null ? gun.MaxReserveAmmo : 0);
    }

    private bool Commit(GunDefinition gun, bool dual, int magazine, int reserve, Hashtable changes = null)
    {
        int nextRevision = revision + 1;
        object[] snapshot = { nextRevision, gun != null ? gun.GunName : "", dual, magazine, reserve };
        if (PhotonNetwork.InRoom)
        {
            if (photonView.ViewID == 0) return false;
            changes = changes ?? new Hashtable();
            changes[StateKey] = snapshot;
            if (!RoundCombatContext.WriteState(changes)) return false;
        }
        ApplySnapshot(snapshot);
        if (gun != null) authority.SetAmmo(gun, magazine, reserve);
        return true;
    }

    public override void OnRoomPropertiesUpdate(Hashtable changed)
    {
        if (changed.TryGetValue(StateKey, out object data)) ApplySnapshot(data);
    }

    public override void OnMasterClientSwitched(Player player) => ReadRoomState();

    private void ReadRoomState()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(StateKey, out object data))
            ApplySnapshot(data);
    }

    private void ApplySnapshot(object data)
    {
        if (!(data is object[] values) || values.Length != 5 || !(values[0] is int incoming) || incoming < 0 ||
            (HasRoundState && incoming <= revision) || !(values[1] is string name) || !(values[2] is bool dual) ||
            !(values[3] is int magazine) || !(values[4] is int reserve) || magazine < 0 || reserve < 0) return;
        GunDefinition gun = name.Length == 0 ? null : GunDefinition.FindByName(name);
        if (name.Length > 0 && gun == null) return;
        revision = incoming;
        stateMatch = RoundCombatContext.MatchIndex;
        stateRound = RoundCombatContext.Number;
        if (gun != null && weapon.CurrentGun == gun && weapon.IsDual == dual)
            weapon.ResetLocalRequests();
        else
            weapon.SetWeapon(gun, dual);
        if (gun != null) weapon.ApplyAuthoritativeAmmo(0, magazine, reserve, name);
    }

    private static bool IsFinite(Vector3 value) =>
        !float.IsNaN(value.x) && !float.IsInfinity(value.x) && !float.IsNaN(value.y) &&
        !float.IsInfinity(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.z);
}
