using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

/// <summary>
/// Agarrar y soltar armas (con F), en red.
///
/// Mismo esquema que los disparos: el jugador PIDE agarrar/soltar y el Master Client
/// decide (asi dos jugadores no pueden agarrar la misma arma a la vez).
/// Despues el Master Client avisa a todos que arma tiene el jugador.
///
/// Reglas:
/// - Manos vacias: agarras el arma.
/// - Tenes una pistola y agarras otra igual: doble pistola (si el arma lo permite).
/// - Tenes otra arma: soltas la tuya y agarras la nueva.
/// - F sin mirar ningun arma: tiras la tuya. Con doble pistola tiras solo una.
/// </summary>
[RequireComponent(typeof(PhotonView))]
public class PlayerInventory : MonoBehaviourPun
{
    [SerializeField] private float maxPickupDistance = 4f;
    [SerializeField] private float throwSpeed = 6f;

    private PlayerWeaponController weapon;
    private GunCombatAuthority authority;
    private PlayerHealth health;

    private void Awake()
    {
        weapon = GetComponent<PlayerWeaponController>();
        authority = GetComponent<GunCombatAuthority>();
        health = GetComponent<PlayerHealth>();
    }

    // =====================================================================
    // Lo llama el jugador local (PlayerWeaponController al apretar F)
    // =====================================================================

    public void RequestPickup(WeaponPickup pickup)
    {
        if (!PhotonNetwork.InRoom)
        {
            ServerPickup(pickup);
            return;
        }

        photonView.RPC(nameof(RpcRequestPickup), RpcTarget.MasterClient, pickup.photonView.ViewID);
    }

    public void RequestDrop(Vector3 position, Vector3 direction)
    {
        if (!PhotonNetwork.InRoom)
        {
            ServerDropOne(position, direction);
            return;
        }

        photonView.RPC(nameof(RpcRequestDrop), RpcTarget.MasterClient, position, direction);
    }

    // =====================================================================
    // RPCs que recibe el Master Client
    // =====================================================================

    [PunRPC]
    private void RpcRequestPickup(int pickupViewId, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || !IsFromOwner(info.Sender))
            return;

        PhotonView pickupView = PhotonView.Find(pickupViewId);
        if (pickupView == null)
            return;

        ServerPickup(pickupView.GetComponent<WeaponPickup>());
    }

    [PunRPC]
    private void RpcRequestDrop(Vector3 position, Vector3 direction, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || !IsFromOwner(info.Sender))
            return;

        ServerDropOne(position, direction);
    }

    // =====================================================================
    // Logica del Master Client
    // =====================================================================

    private void ServerPickup(WeaponPickup pickup)
    {
        if (pickup == null || pickup.IsTaken || pickup.Gun == null)
            return;

        if (health != null && health.IsDead)
            return;

        // No se le cree a alguien que quiere agarrar un arma que esta lejos.
        if (Vector3.Distance(pickup.transform.position, transform.position) > maxPickupDistance)
            return;

        GunDefinition current = weapon.CurrentGun;
        GunDefinition newGun = pickup.Gun;

        if (current == null)
        {
            // Manos vacias.
            GiveWeapon(newGun, false, pickup.MagazineAmmo, pickup.ReserveAmmo);
        }
        else if (current == newGun && newGun.CanDualWield && !weapon.IsDual)
        {
            // Segunda pistola igual: doble pistola, se suman las balas.
            int magazine;
            int reserve;
            authority.GetAmmo(current, out magazine, out reserve);
            GiveWeapon(newGun, true, magazine + pickup.MagazineAmmo, reserve + pickup.ReserveAmmo);
        }
        else if (current != newGun)
        {
            // Arma distinta: tiramos todo lo que tenemos y agarramos la nueva.
            ThrowEverything();
            GiveWeapon(newGun, false, pickup.MagazineAmmo, pickup.ReserveAmmo);
        }
        else
        {
            // Ya tenemos doble pistola de esta arma: no entra otra.
            return;
        }

        pickup.Remove();
    }

    /// <summary>Tira un arma. Con doble pistola tira una sola y se queda con la otra.</summary>
    private void ServerDropOne(Vector3 position, Vector3 direction)
    {
        GunDefinition current = weapon.CurrentGun;
        if (current == null)
            return;

        // La posicion la manda el cliente: si esta muy lejos del jugador usamos la del jugador.
        if (Vector3.Distance(position, transform.position) > maxPickupDistance)
            position = transform.position + Vector3.up * 1.5f;

        int magazine;
        int reserve;
        authority.GetAmmo(current, out magazine, out reserve);

        if (weapon.IsDual)
        {
            // Se reparten las balas entre las dos pistolas.
            int droppedMagazine = magazine / 2;
            int droppedReserve = reserve / 2;

            ThrowGun(current, droppedMagazine, droppedReserve, position, direction);
            GiveWeapon(current, false, magazine - droppedMagazine, reserve - droppedReserve);
        }
        else
        {
            ThrowGun(current, magazine, reserve, position, direction);
            GiveWeapon(null, false, 0, 0);
        }
    }

    /// <summary>Tira todas las armas que tenga (se usa al cambiar por otra distinta).</summary>
    private void ThrowEverything()
    {
        GunDefinition current = weapon.CurrentGun;
        int magazine;
        int reserve;
        authority.GetAmmo(current, out magazine, out reserve);

        Vector3 position = transform.position + Vector3.up * 1.5f;
        Vector3 direction = transform.forward;

        if (weapon.IsDual)
        {
            int halfMagazine = magazine / 2;
            int halfReserve = reserve / 2;
            ThrowGun(current, halfMagazine, halfReserve, position, direction);
            ThrowGun(current, magazine - halfMagazine, reserve - halfReserve, position, -transform.right);
        }
        else
        {
            ThrowGun(current, magazine, reserve, position, direction);
        }
    }

    private void ThrowGun(GunDefinition gun, int magazine, int reserve, Vector3 position, Vector3 direction)
    {
        Vector3 spawnPosition = position + direction.normalized * 0.6f;
        Vector3 velocity = direction.normalized * throwSpeed + Vector3.up * 2f;
        WeaponPickup.Spawn(gun, magazine, reserve, spawnPosition, velocity);
    }

    /// <summary>
    /// Le da un arma al jugador (o null para dejarlo sin arma) en todos los clientes,
    /// junto con sus balas. El arma y las balas viajan en el MISMO mensaje, asi nunca
    /// se ve el arma nueva con las balas de la vieja.
    /// </summary>
    private void GiveWeapon(GunDefinition gun, bool dual, int magazine, int reserve)
    {
        string gunName = "";
        if (gun != null)
        {
            gunName = gun.GunName;
            authority.SetAmmo(gun, magazine, reserve); // la cuenta "oficial" del Master
        }

        if (PhotonNetwork.InRoom)
        {
            // "Buffered" = los jugadores que entren despues tambien reciben este mensaje.
            // Antes borramos los mensajes viejos para que quede guardado solo el ultimo.
            PhotonNetwork.RemoveRPCs(photonView);
            photonView.RPC(nameof(RpcSetWeapon), RpcTarget.AllBuffered, gunName, dual, magazine, reserve);
        }
        else
        {
            EquipLocally(gunName, dual, magazine, reserve);
        }
    }

    // =====================================================================
    // RPC que reciben todos
    // =====================================================================

    [PunRPC]
    private void RpcSetWeapon(string gunName, bool dual, int magazine, int reserve, PhotonMessageInfo info)
    {
        if (info.Sender == null || !info.Sender.IsMasterClient)
            return;

        EquipLocally(gunName, dual, magazine, reserve);
    }

    private void EquipLocally(string gunName, bool dual, int magazine, int reserve)
    {
        GunDefinition gun = null;
        if (gunName != "")
            gun = GunDefinition.FindByName(gunName);

        weapon.SetWeapon(gun, dual);

        if (gun != null)
            weapon.ApplyAuthoritativeAmmo(0, magazine, reserve, gunName);
    }

    private bool IsFromOwner(Player sender)
    {
        return sender != null && photonView.Owner != null &&
               sender.ActorNumber == photonView.Owner.ActorNumber;
    }
}
