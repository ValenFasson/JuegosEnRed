using System.Linq;
using Photon.Pun;
using Shooter.Rounds;
using UnityEngine;

namespace Shooter.Players
{
    // Persistent network avatar: ownership, presentation, spawn and round lifecycle.
    // Movement and combat are separate components; no dependency on either implementation.
    [RequireComponent(typeof(PhotonView), typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed class ShooterPlayer : MonoBehaviourPun
    {
        [SerializeField] private Transform lookPivot;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;
        [SerializeField] private bool hideLocalBody = true;
        private Rigidbody body;
        private Collider[] colliders;
        private Renderer[] renderers;
        private RoundManager rounds;
        private IRoundCombatHealth combatHealth;
        private bool local;
        private int spawnedRound = -1;
        private int confirmedRound = -1;
        private bool appliedPlay;
        public bool IsInitialized { get; private set; }
        public bool IsLocal => local;
        // INTEGRATION: the future movement controller should use CanControl and
        // check chat focus (Cursor.lockState); do not attach the old Hunter controller.
        // Weapon input and Master-side combat must gate independently with RoundCombatContext.
        public bool CanControl => IsInitialized && local && rounds != null && rounds.CanLocalPlay;
        public int RoundNumber => rounds != null ? rounds.RoundNumber : 0;
        public Transform LookPivot => lookPivot;
        public bool TryTestElimination() => local && rounds != null && rounds.ReportLocalElimination();

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>(true).Where(item => item.enabled).ToArray();
            renderers = GetComponentsInChildren<Renderer>(true).Where(item => item.enabled).ToArray();
            foreach (Collider item in colliders) item.enabled = false;
            foreach (Renderer item in renderers) item.enabled = false;
            body.isKinematic = true;
            if (playerCamera != null) playerCamera.enabled = false;
            if (audioListener != null) audioListener.enabled = false;
        }

        private void Start()
        {
            local = PhotonNetwork.InRoom && photonView.IsMine && photonView.OwnerActorNr == PhotonNetwork.LocalPlayer.ActorNumber;
            body.useGravity = local;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rounds = RoundManager.Active;
            if (rounds == null || lookPivot == null || playerCamera == null || audioListener == null)
            { Debug.LogError("ShooterPlayer: assign LookPivot, Camera, AudioListener and RoundManager.", this); return; }
            if (rounds.UsesCombatHealth)
            {
                combatHealth = GetComponent<IRoundCombatHealth>();
                if (combatHealth == null)
                { Debug.LogError("ShooterPlayer: missing IRoundCombatHealth integration.", this); return; }
            }
            playerCamera.enabled = local;
            audioListener.enabled = local;
            IsInitialized = true;
            rounds.StateChanged += ApplyRound;
            ApplyRound();
            if (local) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        }

        private void OnDestroy()
        {
            if (rounds != null) rounds.StateChanged -= ApplyRound;
            if (local) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        private void Update()
        {
            if (!IsInitialized || rounds == null) return;
            if (local && rounds.Phase == RoundPhase.Countdown && spawnedRound == rounds.RoundNumber && confirmedRound != spawnedRound)
                ConfirmSpawn();
            if (local && appliedPlay != CanControl) ApplyRound();
        }

        private void ApplyRound()
        {
            if (rounds == null) return;
            int actor = photonView.OwnerActorNr;
            bool present = PhotonNetwork.InRoom && rounds.IsAlive(actor) &&
                (rounds.Phase == RoundPhase.Countdown || rounds.Phase == RoundPhase.Playing);
            if (rounds.Phase == RoundPhase.Playing && !rounds.CanActorPlay(actor)) present = false;
            if (local && rounds.Phase == RoundPhase.Playing && !CanControl) present = false;
            foreach (Collider item in colliders) if (item != null) item.enabled = present;
            foreach (Renderer item in renderers) if (item != null) item.enabled = present && !(local && hideLocalBody);
            if (!local) return;
            if (PhotonNetwork.InRoom && (rounds.Phase == RoundPhase.Countdown || rounds.Phase == RoundPhase.Playing) &&
                rounds.IsAlive(actor) && rounds.RoundNumber != spawnedRound && rounds.TryGetSpawn(actor, out Pose pose))
            {
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.position = pose.position;
                body.rotation = pose.rotation;
                lookPivot.localRotation = Quaternion.identity;
                spawnedRound = rounds.RoundNumber;
                if (rounds.Phase == RoundPhase.Countdown) ConfirmSpawn();
            }
            bool canPlay = CanControl;
            if (!canPlay && !body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.isKinematic = !canPlay;
            appliedPlay = canPlay;
        }

        private void ConfirmSpawn()
        {
            if (confirmedRound == spawnedRound) return;
            // INTEGRATION: do not acknowledge until the owner has actually applied
            // the combat reset and the Master has published its corresponding state.
            if (rounds.UsesCombatHealth && (combatHealth == null ||
                combatHealth.PreparedRound != spawnedRound || !(combatHealth.CurrentHealth > 0f) ||
                !RoundCombatContext.IsResetConfirmed(photonView.OwnerActorNr, spawnedRound))) return;
            if (rounds.ConfirmLocalSpawn(spawnedRound)) confirmedRound = spawnedRound;
        }
    }
}
