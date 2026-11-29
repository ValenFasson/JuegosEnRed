using Photon.Pun;
using UnityEngine;

/// <summary>
/// Pone un arma en el mapa al empezar la partida.
/// Ponelo en un GameObject vacio en la escena, en el lugar donde queres que aparezca el arma.
/// Solo el Master Client la crea (si no, cada jugador crearia una copia).
/// </summary>
public class WeaponSpawner : MonoBehaviourPunCallbacks
{
    [SerializeField] private GunDefinition gun;

    private bool spawned;

    private void Start()
    {
        TrySpawn();
    }

    public override void OnJoinedRoom()
    {
        TrySpawn();
    }

    private void TrySpawn()
    {
        if (spawned || gun == null)
            return;

        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
            return;

        spawned = true;
        WeaponPickup.Spawn(gun, -1, -1, transform.position, Vector3.zero);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(transform.position, new Vector3(0.5f, 0.2f, 0.5f));
    }
}
