using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Shooter.Rounds;

/// <summary>
/// Receives fire/reload requests on the attacker's PhotonView. The Master Client
/// validates the request, performs the hitscan, and is the only caller that applies damage.
/// </summary>
[RequireComponent(typeof(PhotonView))]
public sealed class GunCombatAuthority : MonoBehaviourPunCallbacks
{
    [SerializeField] private GunDefinition[] gunCatalog;
    [SerializeField, Min(0f)] private float eyeHeight = 1.5f;
    [SerializeField, Min(0f)] private float maxOriginDistance = 4f;
    [SerializeField] private LayerMask hitMask = ~0;

    private sealed class WeaponState
    {
        public int Magazine;
        public int Reserve;
        public double NextShotAt;
        public double ReloadCompletesAt;
        public bool IsReloading;
        public GunDefinition Definition;
    }

    private readonly Dictionary<string, WeaponState> states = new Dictionary<string, WeaponState>();
    private PlayerWeaponController weaponController;
    private PlayerInventory inventory;
    private NetworkPlayerStats stats;
    private int lastSequence;
    private int lastEquipment = -1;
    private int lastShotSoundSequence; // ultimo disparo ajeno que ya sono

    private bool IsAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

    private void Awake()
    {
        weaponController = GetComponent<PlayerWeaponController>();
        inventory = GetComponent<PlayerInventory>();
        stats = GetComponent<NetworkPlayerStats>();
    }

    private void Start()
    {
        if (weaponController != null && weaponController.CurrentGun != null)
            GetState(weaponController.CurrentGun);
    }

    private void Update()
    {
        if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
            return;

        double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.time;
        foreach (KeyValuePair<string, WeaponState> entry in states)
        {
            WeaponState state = entry.Value;
            if (!state.IsReloading || now < state.ReloadCompletesAt)
                continue;

            CompleteReload(state, entry.Key, 0);
        }
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (newMasterClient == PhotonNetwork.LocalPlayer &&
            weaponController != null && weaponController.CurrentGun != null)
        {
            GunDefinition gun = weaponController.CurrentGun;
            WeaponState state = GetState(gun);
            RestoreState(gun.GunName, state);
        }
    }

    public void RequestShot(GunDefinition gun, int sequence, Vector3 origin, Vector3 direction)
    {
        if (gun == null || !IsLocalOwner() || !RoundCombatContext.CanLocalPlay)
            return;

        if (!PhotonNetwork.InRoom)
        {
            ProcessShot(gun, sequence, origin, direction, 0);
            return;
        }

        photonView.RPC(nameof(RpcRequestShot), RpcTarget.MasterClient,
            gun.GunName, sequence, origin, direction, RoundCombatContext.MatchIndex, RoundCombatContext.Number,
            inventory != null ? inventory.EquipmentRevision : 0);
    }

    public void RequestReload(GunDefinition gun, int sequence)
    {
        if (gun == null || !IsLocalOwner() || !RoundCombatContext.CanLocalPlay)
            return;

        if (!PhotonNetwork.InRoom)
        {
            BeginReload(gun, sequence, 0);
            return;
        }

        photonView.RPC(nameof(RpcRequestReload), RpcTarget.MasterClient,
            gun.GunName, sequence, RoundCombatContext.MatchIndex, RoundCombatContext.Number,
            inventory != null ? inventory.EquipmentRevision : 0);
    }

    [PunRPC]
    private void RpcRequestShot(string gunName, int sequence, Vector3 origin, Vector3 direction,
        int match, int round, int equipment, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || !IsRequestFromOwner(info.Sender) ||
            !RoundCombatContext.Accepts(match, round, info.Sender.ActorNumber) ||
            (inventory != null && equipment != inventory.EquipmentRevision))
            return;

        GunDefinition gun = FindGun(gunName);
        if (gun == null)
            return;

        ProcessShot(gun, sequence, origin, direction, info.Sender.ActorNumber);
    }

    /// <summary>
    /// Lo manda el Master Client a todos: cada cliente crea su propia bala.
    /// Solo la bala del Master Client hace daño, las demas son visuales.
    /// </summary>
    [PunRPC]
    private void RpcSpawnBullet(string gunName, Vector3 origin, Vector3 direction, int shooterActor, int sequence,
        float multiplier, int match, int round, PhotonMessageInfo info)
    {
        if (info.Sender == null || !info.Sender.IsMasterClient ||
            !RoundCombatContext.Accepts(match, round, shooterActor))
            return;

        GunDefinition gun = FindGun(gunName);
        if (gun == null) return;
        FinalKillcam.RecordShot(shooterActor, sequence, gun, origin, direction);

        // El que disparo ya creo su bala visual al apretar el click (para no sentir lag).
        if (photonView.IsMine && !PhotonNetwork.IsMasterClient)
            return;

        // El disparo de otro jugador: lo escuchamos en 3D desde su posicion.
        // (El que dispara ya escucho su propio disparo en PlayerWeaponController.)
        // La escopeta manda un RPC por perdigon: el sonido va una sola vez por disparo.
        if (!photonView.IsMine && sequence != lastShotSoundSequence)
        {
            lastShotSoundSequence = sequence;
            PlayerSounds sounds = GetComponent<PlayerSounds>();
            if (sounds != null)
                sounds.PlayClip(gun.Audio.Shot, 1f);
        }

        SpawnBullet(gun, origin, direction, PhotonNetwork.IsMasterClient, shooterActor, sequence, multiplier, match, round);
    }

    /// <summary>Crea una bala local. canDamage solo debe ser true en el Master Client (u offline).</summary>
    public void SpawnBullet(GunDefinition gun, Vector3 origin, Vector3 direction, bool canDamage,
        int shooterActor, int sequence, float multiplier = 1f, int match = -1, int round = -1)
    {
        if (gun == null || gun.ProjectilePrefab == null)
            return;

        // Del pool: reusa una bala apagada si hay, o crea una nueva si no.
        Bullet bullet = BulletPool.Get(gun.ProjectilePrefab, origin, Quaternion.LookRotation(direction));
        // Se dibuja saliendo de la punta del arma (si no hay, desde el origen).
        Vector3 visualStart = origin;
        Transform muzzle = weaponController != null ? weaponController.GetMuzzle(sequence) : null;
        if (muzzle != null)
            visualStart = muzzle.position;

        bullet.Launch(gun, direction, visualStart, transform, hitMask, canDamage, shooterActor, sequence, multiplier,
            match < 0 ? RoundCombatContext.MatchIndex : match, round < 0 ? RoundCombatContext.Number : round);
    }

    [PunRPC]
    private void RpcRequestReload(string gunName, int sequence, int match, int round, int equipment, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || !IsRequestFromOwner(info.Sender) ||
            !RoundCombatContext.Accepts(match, round, info.Sender.ActorNumber) ||
            (inventory != null && equipment != inventory.EquipmentRevision))
            return;

        GunDefinition gun = FindGun(gunName);
        if (gun == null)
            return;

        BeginReload(gun, sequence, info.Sender.ActorNumber);
    }

    [PunRPC]
    private void RpcSetOwnerAmmo(int sequence, int magazine, int reserve, string gunName,
        int match, int round, int equipment, PhotonMessageInfo info)
    {
        if (PhotonNetwork.InRoom && (info.Sender == null || !info.Sender.IsMasterClient))
            return;

        if (!IsLocalOwner() || weaponController == null)
            return;

        if (match != RoundCombatContext.MatchIndex || round != RoundCombatContext.Number ||
            (inventory != null && equipment != inventory.EquipmentRevision)) return;

        weaponController.ApplyAuthoritativeAmmo(sequence, magazine, reserve, gunName);
    }

    private void ProcessShot(GunDefinition gun, int sequence, Vector3 origin, Vector3 direction, int shooterActor)
    {
        if (!CanProcess(gun, sequence, shooterActor) || !IsFinite(origin) || !IsFinite(direction)) return;
        WeaponState state = GetState(gun);
        double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.time;
        PlayerHealth shooterHealth = GetComponent<PlayerHealth>();

        // Solo se puede disparar el arma que el jugador tiene en la mano.
        bool holdsGun = weaponController != null && weaponController.CurrentGun == gun;
        if (!holdsGun)
            return;

        bool valid = gun.FireMode != GunFireMode.Burst &&
                     (shooterHealth == null || !shooterHealth.IsDead) &&
                     direction.sqrMagnitude > 0.9f &&
                     direction.sqrMagnitude < 1.1f &&
                     !state.IsReloading &&
                     now >= state.NextShotAt &&
                     state.Magazine > 0;

        if (!valid)
        {
            SendAmmoToOwner(sequence, state);
            return;
        }

        state.Magazine--;
        state.NextShotAt = now + weaponController.CadenceSeconds; // con doble pistola es mas rapido

        // El cliente manda desde donde disparo (la camara cambia de altura al agacharse).
        // Si el origen queda muy lejos del jugador no se le cree y se usa la altura de ojos.
        if (Vector3.Distance(origin, transform.position) > maxOriginDistance)
            origin = transform.position + Vector3.up * (eyeHeight * transform.lossyScale.y);

        // La escopeta tira varios perdigones, cada uno con su desvio.
        for (int i = 0; i < gun.ProjectilesPerShot; i++)
        {
            Vector3 pelletDirection = gun.GetSpreadDirection(direction.normalized);

            if (gun.UseProjectile)
                FireProjectile(gun, origin, pelletDirection, shooterActor, sequence);
            else
                ResolveHitscan(gun, origin, pelletDirection, shooterActor, sequence);
        }

        SendAmmoToOwner(sequence, state);
    }

    private void FireProjectile(GunDefinition gun, Vector3 origin, Vector3 direction, int shooterActor, int sequence)
    {
        if (!PhotonNetwork.InRoom)
        {
            SpawnBullet(gun, origin, direction, true, shooterActor, sequence, stats != null ? stats.DamageMultiplier : 1f);
            return;
        }

        photonView.RPC(nameof(RpcSpawnBullet), RpcTarget.All,
            gun.GunName, origin, direction, shooterActor, sequence, stats != null ? stats.DamageMultiplier : 1f,
            RoundCombatContext.MatchIndex, RoundCombatContext.Number);
    }

    private void ResolveHitscan(GunDefinition gun, Vector3 origin, Vector3 direction, int shooterActor, int sequence)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, direction, gun.Range, hitMask,
            QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider != null && PlayerHitboxes.IgnoreForBullets(hit.collider))
                continue;

            if (hit.collider == null || hit.collider.transform == transform ||
                hit.collider.transform.IsChildOf(transform))
                continue;

            PlayerHealth target = hit.collider.GetComponentInParent<PlayerHealth>();
            if (target != null)
            {
                bool headshot = target.IsHeadshot(hit.collider);
                float damage = gun.BaseDamage * (headshot ? gun.HeadshotMultiplier : 1f) *
                    (stats != null ? stats.DamageMultiplier : 1f);
                target.ApplyDamageFromMaster(damage, shooterActor, sequence, incoming: -direction, point: hit.point, origin: origin, gun: gun);
            }

            GameObject impact = gun.Effects.Impact;
            if (impact != null)
            {
                GameObject instance = Instantiate(impact, hit.point, Quaternion.LookRotation(hit.normal));
                Destroy(instance, 3f);
            }

            break;
        }
    }

    private void BeginReload(GunDefinition gun, int sequence, int shooterActor)
    {
        if (!CanProcess(gun, sequence, shooterActor)) return;
        WeaponState state = GetState(gun);
        double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.time;

        if (state.IsReloading || state.Magazine >= GetMagazineSize(state) || state.Reserve <= 0)
        {
            SendAmmoToOwner(sequence, state);
            return;
        }

        state.IsReloading = true;
        if (PhotonNetwork.InRoom)
        {
            state.ReloadCompletesAt = now + gun.ReloadTime;
            PersistState(gun.GunName, state);
            return;
        }

        state.ReloadCompletesAt = now + gun.ReloadTime;
        offlineReloadSequence[gun.GunName] = sequence;
    }

    private readonly Dictionary<string, int> offlineReloadSequence = new Dictionary<string, int>();

    private void CompleteReload(WeaponState state, string gunName, int sequence)
    {
        int transfer = Mathf.Max(0, Mathf.Min(GetMagazineSize(state) - state.Magazine, state.Reserve));
        state.Magazine += transfer;
        state.Reserve -= transfer;
        state.IsReloading = false;
        state.ReloadCompletesAt = 0d;
        PersistState(gunName, state);

        if (!PhotonNetwork.InRoom && offlineReloadSequence.TryGetValue(gunName, out int storedSequence))
        {
            sequence = storedSequence;
            offlineReloadSequence.Remove(gunName);
        }

        SendAmmoToOwner(sequence, state);
    }

    private WeaponState GetState(GunDefinition gun)
    {
        if (!states.TryGetValue(gun.GunName, out WeaponState state))
        {
            state = new WeaponState
            {
                Definition = gun,
                Magazine = gun.MagazineSize,
                Reserve = gun.MaxReserveAmmo
            };

            if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
                RestoreState(gun.GunName, state);

            states.Add(gun.GunName, state);
        }

        return state;
    }

    private GunDefinition FindGun(string gunName)
    {
        if (gunCatalog != null)
        {
            foreach (GunDefinition gun in gunCatalog)
            {
                if (gun != null && gun.GunName == gunName)
                    return gun;
            }
        }

        if (weaponController != null && weaponController.CurrentGun != null &&
            weaponController.CurrentGun.GunName == gunName)
            return weaponController.CurrentGun;

        return GunDefinition.FindByName(gunName);
    }

    /// <summary>Tamaño del cargador del arma (el doble si el jugador la tiene doble).</summary>
    private int GetMagazineSize(WeaponState state)
    {
        if (weaponController != null && weaponController.CurrentGun == state.Definition)
            return weaponController.MagazineSize;

        return state.Definition.MagazineSize;
    }

    /// <summary>
    /// Solo Master Client: pone las balas de un arma (al agarrarla del piso).
    /// No le avisa al dueño: las balas le llegan junto con el arma (PlayerInventory.RpcSetWeapon).
    /// </summary>
    public void SetAmmo(GunDefinition gun, int magazine, int reserve)
    {
        if (!IsAuthority || gun == null) return;
        WeaponState state = GetState(gun);
        state.Magazine = Mathf.Max(0, magazine);
        state.Reserve = Mathf.Max(0, reserve);
        state.IsReloading = false;
        state.ReloadCompletesAt = 0d;
        PersistState(gun.GunName, state);
    }

    /// <summary>Solo Master Client: cuantas balas tiene un arma (al soltarla).</summary>
    public void GetAmmo(GunDefinition gun, out int magazine, out int reserve)
    {
        WeaponState state = GetState(gun);
        magazine = state.Magazine;
        reserve = state.Reserve;
    }

    private void SendAmmoToOwner(int sequence, WeaponState state)
    {
        if (PhotonNetwork.InRoom)
            PersistState(state.Definition.GunName, state);

        // Se manda tambien el nombre del arma: asi el cliente ignora balas de un arma que ya no tiene.
        string gunName = state.Definition.GunName;

        if (!PhotonNetwork.InRoom)
        {
            if (weaponController != null)
                weaponController.ApplyAuthoritativeAmmo(sequence, state.Magazine, state.Reserve, gunName);
            return;
        }

        Player owner = photonView.Owner;
        if (owner != null)
        {
            photonView.RPC(nameof(RpcSetOwnerAmmo), owner, sequence, state.Magazine, state.Reserve, gunName,
                RoundCombatContext.MatchIndex, RoundCombatContext.Number, inventory != null ? inventory.EquipmentRevision : 0);
        }
    }

    private bool IsLocalOwner()
    {
        return !PhotonNetwork.InRoom || photonView.IsMine;
    }

    private bool IsRequestFromOwner(Player sender)
    {
        return sender != null && photonView.Owner != null &&
               sender.ActorNumber == photonView.Owner.ActorNumber;
    }

    private void PersistState(string gunName, WeaponState state)
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || PhotonNetwork.CurrentRoom == null)
            return;

        string prefix = GetStatePropertyPrefix(gunName, RoundCombatContext.Number);
        RoundCombatContext.WriteState(new Hashtable
        {
            { prefix + "mag", state.Magazine },
            { prefix + "reserve", state.Reserve },
            { prefix + "next", state.NextShotAt },
            { prefix + "reload", state.ReloadCompletesAt }
        });
    }

    private void RestoreState(string gunName, WeaponState state)
    {
        string prefix = GetStatePropertyPrefix(gunName, RoundCombatContext.Number);
        Hashtable properties = PhotonNetwork.CurrentRoom.CustomProperties;

        // El maximo es el doble por si tiene doble pistola.
        if (properties.TryGetValue(prefix + "mag", out object magazine) && magazine is int mag)
            state.Magazine = Mathf.Clamp(mag, 0, state.Definition.MagazineSize * 2);
        if (properties.TryGetValue(prefix + "reserve", out object reserve) && reserve is int reserveAmmo)
            state.Reserve = Mathf.Clamp(reserveAmmo, 0, state.Definition.MaxReserveAmmo * 2);
        if (properties.TryGetValue(prefix + "next", out object nextShot) && nextShot is double nextAt)
            state.NextShotAt = nextAt;
        if (properties.TryGetValue(prefix + "reload", out object reload) && reload is double reloadAt)
        {
            state.ReloadCompletesAt = reloadAt;
            state.IsReloading = reloadAt > PhotonNetwork.Time;
            if (!state.IsReloading)
                state.ReloadCompletesAt = 0d;
        }
    }

    // El inventario guarda la munición al equipar. Los disparos y recargas se
    // publican por separado, incluso si cambia el Master entre rondas.
    public void GetPreviousRoundAmmo(GunDefinition gun, out int magazine, out int reserve)
    {
        string prefix = GetStatePropertyPrefix(gun.GunName, RoundCombatContext.Number - 1);
        Hashtable properties = PhotonNetwork.CurrentRoom.CustomProperties;
        magazine = properties.TryGetValue(prefix + "mag", out object m) && m is int mag
            ? Mathf.Clamp(mag, 0, weaponController.MagazineSize) : weaponController.MagazineAmmo;
        reserve = properties.TryGetValue(prefix + "reserve", out object r) && r is int ammo
            ? Mathf.Clamp(ammo, 0, weaponController.MaxReserveAmmo) : weaponController.ReserveAmmo;
    }

    private string GetStatePropertyPrefix(string gunName, int round)
    {
        int actorNumber = photonView.Owner != null ? photonView.Owner.ActorNumber : 0;
        string safeGunName = gunName.Replace(" ", "_");
        return $"weapon.{RoundCombatContext.MatchIndex}.{round}.{actorNumber}.{safeGunName}.";
    }

    public void ResetForRound()
    {
        if (!IsAuthority) return;
        states.Clear();
        offlineReloadSequence.Clear();
        lastSequence = 0;
        lastEquipment = -1;
    }

    private bool CanProcess(GunDefinition gun, int sequence, int actor)
    {
        if (!IsAuthority || weaponController == null || weaponController.CurrentGun != gun ||
            !RoundCombatContext.CanPlay(actor) || (stats != null && !stats.IsAlive)) return false;
        int equipment = inventory != null ? inventory.EquipmentRevision : 0;
        if (equipment != lastEquipment) { lastEquipment = equipment; lastSequence = 0; }
        if (sequence <= lastSequence) return false;
        lastSequence = sequence;
        return true;
    }

    private static bool IsFinite(Vector3 value) =>
        !float.IsNaN(value.x) && !float.IsInfinity(value.x) && !float.IsNaN(value.y) &&
        !float.IsInfinity(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.z);
}
