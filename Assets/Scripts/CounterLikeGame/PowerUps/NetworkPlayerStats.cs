using System;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Shooter.Rounds;
using Hashtable = ExitGames.Client.Photon.Hashtable;

[DisallowMultipleComponent]
[RequireComponent(typeof(PhotonView))]
public class NetworkPlayerStats : MonoBehaviourPunCallbacks
{
    [SerializeField] private float maxHealth = 100f;

    private PowerUpState state;
    private int stateMatch = -1;
    private int stateRound = -1;

    public event Action StateChanged;
    public event Action Died;

    public float Health => state.Health;
    public float MaxHealth => state.MaxHealth;
    public bool IsAlive => state.IsAlive;
    public float SpeedMultiplier => state.GetSpeedMultiplier(CurrentTime);
    public float DamageMultiplier => state.GetDamageMultiplier(CurrentTime);
    public float SpeedSecondsRemaining => (float)Math.Max(0d, state.SpeedUntil - CurrentTime);
    public float DamageSecondsRemaining => (float)Math.Max(0d, state.DamageUntil - CurrentTime);
    public float OverhealSecondsRemaining => (float)Math.Max(0d, state.OverhealUntil - CurrentTime);
    public float OverhealHealth => Math.Max(0f, Health - MaxHealth);

    private string StateKey => $"powerups.player.{RoundCombatContext.MatchIndex}.{RoundCombatContext.Number}.{photonView.ViewID}";
    public bool HasRoundState => stateMatch == RoundCombatContext.MatchIndex && stateRound == RoundCombatContext.Number;
    private bool HasAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;
    public static double CurrentTime => PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;

    private void Awake()
    {
        state = new PowerUpState(maxHealth);
    }

    private void Start()
    {
        SynchronizeState();
    }

    private void Update()
    {
        if (!HasAuthority || state.OverhealUntil == 0d || CurrentTime < state.OverhealUntil)
            return;

        PowerUpState next = state.Copy();
        if (next.TryExpireOverheal(CurrentTime)) Commit(next);
    }

    public override void OnJoinedRoom()
    {
        SynchronizeState();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        SynchronizeState();
    }

    public override void OnRoomPropertiesUpdate(Hashtable changedProperties)
    {
        if (changedProperties.TryGetValue(StateKey, out object data))
            ReadState(data);
    }

    // El manager del shooter debe llamar esto desde el Master al iniciar una ronda.
    public void ResetForRound()
    {
        ResetAuthoritativeState();
    }

    public bool ResetAuthoritativeState()
    {
        if (!HasAuthority) return false;
        PowerUpState next = state.Copy();
        next.ResetForRound();
        return Commit(next);
    }

    public bool TryApplyPowerUp(PowerUpType type, float amount, float duration, Hashtable additionalRoomChanges = null)
    {
        if (!HasAuthority || !PowerUpSpawner.IsFPSScene(gameObject.scene) ||
            !RoundCombatContext.CanPlay(photonView.OwnerActorNr))
            return false;

        PowerUpState next = state.Copy();
        return next.TryApply(type, amount, duration, CurrentTime) && Commit(next, additionalRoomChanges);
    }

    // Punto compartido con el hitscan del equipo: una sola autoridad para la vida.
    public bool TryApplyDamageFromMaster(float damage)
    {
        if (!HasAuthority || !RoundCombatContext.CanPlay(photonView.OwnerActorNr)) return false;
        PowerUpState next = state.Copy();
        return next.TryDamage(damage, CurrentTime) && Commit(next);
    }

    private bool Commit(PowerUpState next, Hashtable additionalChanges = null)
    {
        if (PhotonNetwork.InRoom)
        {
            if (photonView.ViewID == 0)
                return false;

            Hashtable changes = additionalChanges ?? new Hashtable();
            changes[StateKey] = next.ToNetworkData();
            if (!RoundCombatContext.WriteState(changes))
                return false;
        }

        // Actualizar la autoridad antes del callback evita perder daño/curación simultáneos.
        ApplyState(next);
        return true;
    }

    private void SynchronizeState()
    {
        if (!PhotonNetwork.InRoom || photonView.ViewID == 0)
            return;

        Hashtable properties = PhotonNetwork.CurrentRoom.CustomProperties;
        if (properties.TryGetValue(StateKey, out object data))
            ReadState(data);
        else if (PhotonNetwork.IsMasterClient)
            Commit(state);
    }

    private void ReadState(object data)
    {
        if (PowerUpState.TryFromNetworkData(data, maxHealth, out PowerUpState next) && (!HasRoundState || next.Revision > state.Revision))
        {
            ApplyState(next);
        }
    }

    private void ApplyState(PowerUpState next)
    {
        bool wasAlive = state.IsAlive;
        state = next;
        stateMatch = RoundCombatContext.MatchIndex;
        stateRound = RoundCombatContext.Number;
        StateChanged?.Invoke();
        if (wasAlive && !state.IsAlive)
            Died?.Invoke();
    }
}
