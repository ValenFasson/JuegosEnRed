using Photon.Pun;
using Shooter.Rounds;
using UnityEngine;

/// <summary>Conecta la preparación de rondas con vida, equipo y munición del jugador.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkPlayerStats), typeof(PlayerInventory))]
public sealed class ShooterCombatLifecycle : MonoBehaviourPun
{
    private NetworkPlayerStats stats;
    private PlayerInventory inventory;
    private GunCombatAuthority authority;
    private PlayerWeaponController weapon;
    private int resetMatch = -1;
    private int resetRound = -1;
    private int localMatch = -1;
    private int localRound = -1;

    public static bool InputAvailable => RoundCombatContext.CanLocalPlay &&
        !Shooter.Flow.ShooterFlowHud.IsLeaveOpen && !Shooter.Chat.RoomTextChat.IsEditing &&
        (Shooter.Flow.ShooterSceneFlow.Active == null || Cursor.lockState == CursorLockMode.Locked);

    private void Awake()
    {
        stats = GetComponent<NetworkPlayerStats>();
        inventory = GetComponent<PlayerInventory>();
        authority = GetComponent<GunCombatAuthority>();
        weapon = GetComponent<PlayerWeaponController>();
    }

    private void OnEnable() => stats.Died += inventory.DropOnDeath;

    private void OnDisable() => stats.Died -= inventory.DropOnDeath;

    private void Update()
    {
        if (!PhotonNetwork.InRoom || !RoundCombatContext.Enabled ||
            RoundCombatContext.Phase != RoundPhase.Countdown || photonView.ViewID == 0) return;
        int match = RoundCombatContext.MatchIndex;
        int round = RoundCombatContext.Number;
        int actor = photonView.OwnerActorNr;
        if (!RoundManager.Active.CanActorPrepare(actor, round)) return;

        if (PhotonNetwork.IsMasterClient && !RoundCombatContext.IsMasterResetConfirmed(actor, match, round))
        {
            if (resetMatch != match || resetRound != round)
            {
                authority.ResetForRound();
                if (!stats.ResetAuthoritativeState() || !inventory.ResetForRound()) return;
                resetMatch = match;
                resetRound = round;
            }
            RoundCombatContext.ConfirmMasterReset(actor, match, round);
        }

        if (photonView.IsMine && (localMatch != match || localRound != round) &&
            RoundCombatContext.IsMasterResetConfirmed(actor, match, round) &&
            stats.HasRoundState && inventory.HasRoundState)
        {
            weapon.ResetLocalRequests();
            if (RoundCombatContext.ConfirmLocalReset(match, round))
            {
                localMatch = match;
                localRound = round;
            }
        }
    }
}
