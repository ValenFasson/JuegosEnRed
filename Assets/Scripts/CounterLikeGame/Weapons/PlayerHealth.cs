using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Events;
using Shooter.Rounds;

/// <summary>
/// Mirrored health state. The Master Client calculates damage and publishes the
/// resulting value; all clients only apply the confirmed health value.
/// </summary>
[RequireComponent(typeof(PhotonView))]
public sealed class PlayerHealth : MonoBehaviourPunCallbacks
{
    [SerializeField, Min(1f)] private float maximumHealth = 100f;
    [SerializeField] private Transform headHitbox;
    [SerializeField] private UnityEvent<float> onHealthChanged;
    [SerializeField] private UnityEvent onDied;

    // Solo impactos validados por el Master. La direccion apunta hacia el origen.
    public static event System.Action<PlayerHealth, int, Vector3, bool, Vector3, float> HitConfirmed;

    private float currentHealth;
    private string healthPropertyKey;
    private NetworkPlayerStats stats;

    public float CurrentHealth => stats != null ? stats.Health : currentHealth;
    public float MaximumHealth => stats != null ? stats.MaxHealth : maximumHealth;
    public bool IsDead => CurrentHealth <= 0f;

    private void Awake()
    {
        currentHealth = maximumHealth;
        stats = GetComponent<NetworkPlayerStats>();
    }

    public override void OnEnable()
    {
        base.OnEnable();
        if (stats != null) stats.StateChanged += ApplyStats;
    }

    public override void OnDisable()
    {
        if (stats != null) stats.StateChanged -= ApplyStats;
        base.OnDisable();
    }

    private void ApplyStats()
    {
        SetHealth(stats.Health);
    }

    private void Start()
    {
        if (stats != null)
        {
            ApplyStats();
            return;
        }
        if (!PhotonNetwork.InRoom)
            return;

        healthPropertyKey = GetHealthPropertyKey();
        ApplyRoomHealthIfPresent();

        if (PhotonNetwork.IsMasterClient && !PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(healthPropertyKey))
            PublishHealth(currentHealth, -1, -1);
    }

    public bool IsHeadshot(Collider hitCollider)
    {
        if (headHitbox == null || hitCollider == null)
            return hitCollider != null && hitCollider.transform.name == "Head";

        return hitCollider.transform == headHitbox || hitCollider.transform.IsChildOf(headHitbox);
    }

    /// <summary>Called on the Master Client's copy after its hitscan finds this player.</summary>
    public void ApplyDamageFromMaster(float damage, int attackerActor, int shotSequence, int match = -1, int round = -1,
        Vector3 incoming = default, Vector3 point = default, Vector3 origin = default, GunDefinition gun = null)
    {
        if (match < 0) match = RoundCombatContext.MatchIndex;
        if (round < 0) round = RoundCombatContext.Number;
        if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f || IsDead ||
            (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient) ||
            !RoundCombatContext.Accepts(match, round, photonView.OwnerActorNr) ||
            (attackerActor > 0 && !RoundCombatContext.Accepts(match, round, attackerActor)))
            return;

        if (stats != null)
        {
            float before = stats.OverhealSecondsRemaining > 0 ? stats.Health : Mathf.Min(stats.Health, stats.MaxHealth);
            if (!stats.TryApplyDamageFromMaster(damage)) return;
            float applied = Mathf.Max(0f, before - stats.Health);
            if (IsDead && RoundCombatContext.Enabled)
                RoundCombatContext.ReportElimination(photonView.OwnerActorNr, attackerActor, match, round,
                    origin, point, gun != null ? gun.GunName : "", shotSequence);
            if (PhotonNetwork.InRoom)
                photonView.RPC(nameof(RpcSetHealth), RpcTarget.AllViaServer, stats.Health, attackerActor,
                    shotSequence, match, round, incoming, point, applied);
            else
                HitConfirmed?.Invoke(this, attackerActor, incoming, IsDead, point, applied);
            return;
        }

        float nextHealth = Mathf.Max(0f, currentHealth - damage);
        if (Mathf.Approximately(nextHealth, currentHealth))
            return;

        if (!PhotonNetwork.InRoom)
        {
            float applied = currentHealth - nextHealth;
            SetHealth(nextHealth);
            HitConfirmed?.Invoke(this, attackerActor, incoming, IsDead, point, applied);
            return;
        }

        PublishHealth(nextHealth, attackerActor, shotSequence, incoming, point, currentHealth - nextHealth);
    }

    [PunRPC]
    private void RpcSetHealth(float health, int attackerActor, int shotSequence, int match, int round, Vector3 incoming,
        Vector3 point, float applied, PhotonMessageInfo info)
    {
        if (PhotonNetwork.InRoom && (info.Sender == null || !info.Sender.IsMasterClient))
            return;

        if (match != RoundCombatContext.MatchIndex || round != RoundCombatContext.Number) return;
        if (stats == null) SetHealth(health);
        if (attackerActor > 0)
            HitConfirmed?.Invoke(this, attackerActor, incoming, health <= 0f, point, applied);

        // Este RPC solo se manda cuando alguien recibe daño (attackerActor es -1 al iniciar).
        // Si el que pego soy yo, suena el hitmarker (o el sonido de kill).
        if (attackerActor == PhotonNetwork.LocalPlayer.ActorNumber && PlayerSounds.Local != null)
            PlayerSounds.Local.PlayHit(health <= 0f);
    }

    public override void OnRoomPropertiesUpdate(Hashtable changedProperties)
    {
        if (stats != null) return;
        if (string.IsNullOrEmpty(healthPropertyKey) || !changedProperties.ContainsKey(healthPropertyKey))
            return;

        ApplyRoomHealthIfPresent();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        // Room Custom Properties outlive the Master Client that wrote them.
        ApplyRoomHealthIfPresent();
    }

    private void PublishHealth(float health, int attackerActor, int shotSequence, Vector3 incoming = default,
        Vector3 point = default, float applied = 0f)
    {
        // Update the authoritative copy immediately so multiple hits in one network
        // interval cannot apply damage against stale health. SetHealth is idempotent
        // when the room-property update or RPC later carries the same value.
        SetHealth(health);

        if (PhotonNetwork.CurrentRoom != null)
        {
            PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable
            {
                { healthPropertyKey, health }
            });
        }

        photonView.RPC(nameof(RpcSetHealth), RpcTarget.AllViaServer, health, attackerActor, shotSequence,
            RoundCombatContext.MatchIndex, RoundCombatContext.Number, incoming, point, applied);
    }

    private void ApplyRoomHealthIfPresent()
    {
        if (PhotonNetwork.CurrentRoom == null || string.IsNullOrEmpty(healthPropertyKey))
            return;

        if (PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(healthPropertyKey, out object value) && value is float health)
            SetHealth(health);
    }

    private string GetHealthPropertyKey()
    {
        int actorNumber = photonView.Owner != null ? photonView.Owner.ActorNumber : photonView.OwnerActorNr;
        return "player_health_" + actorNumber;
    }

    private void SetHealth(float health)
    {
        float oldHealth = currentHealth;
        float newHealth = stats != null ? Mathf.Max(0f, health) : Mathf.Clamp(health, 0f, maximumHealth);
        if (Mathf.Approximately(oldHealth, newHealth))
            return;

        currentHealth = newHealth;
        onHealthChanged?.Invoke(currentHealth);

        if (oldHealth > 0f && currentHealth <= 0f)
        {
            HandleDeath();
            onDied?.Invoke();
        }
    }

    private void HandleDeath()
    {
        // El movimiento (PlayerMovement) se frena solo cuando IsDead es true,
        // asi que no hace falta desactivarlo aca.

        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }
    }
}
