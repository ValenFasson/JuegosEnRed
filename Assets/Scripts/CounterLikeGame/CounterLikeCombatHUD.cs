using Photon.Pun;
using UnityEngine;

/// <summary>
/// Crea el HUD del jugador (vida, arma, balas, mira, cartel de agarrar, mira del sniper)
/// solo para el jugador local.
/// El HUD es un prefab con Canvas: Assets/Prefabs/UI/PlayerHUD.prefab.
/// Para cambiar como se ve, abri ese prefab; lo que actualiza los valores es PlayerHudView.
/// </summary>
[RequireComponent(typeof(PhotonView))]
public sealed class CounterLikeCombatHUD : MonoBehaviourPun
{
    [Tooltip("Prefab del HUD (Canvas). Se instancia solo para el jugador local.")]
    [SerializeField] private PlayerHudView hudPrefab;

    private PlayerHudView hud;

    private bool IsLocalPlayer => !PhotonNetwork.InRoom || photonView.IsMine;

    private void Start()
    {
        if (!IsLocalPlayer || hudPrefab == null)
            return;

        hud = Instantiate(hudPrefab);
        hud.name = hudPrefab.name;
        hud.Bind(gameObject);
    }

    private void OnDestroy()
    {
        if (hud != null)
            Destroy(hud.gameObject);
    }
}
