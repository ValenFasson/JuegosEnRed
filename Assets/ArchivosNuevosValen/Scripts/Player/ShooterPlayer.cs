using System.Linq;
using Photon.Pun;
using Shooter.Rounds;
using UnityEngine;

namespace Shooter.Players
{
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

        private bool local;
        private bool appliedPlay;

        private int spawnedRound = -1;
        private int confirmedRound = -1;

        public bool IsInitialized { get; private set; }

        public bool IsLocal => local;
        public bool CanControl => IsInitialized && local && rounds != null && rounds.CanLocalPlay;

        public int RoundNumber => rounds != null ? rounds.RoundNumber : 0;

        public Transform LookPivot => lookPivot;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();

            colliders = GetComponentsInChildren<Collider>(true).Where(item => item.enabled).ToArray();
            renderers = GetComponentsInChildren<Renderer>(true).Where(item => item.enabled).ToArray();

            SetPresentation(false);

            body.isKinematic = true;

            if (playerCamera != null)
            {
                playerCamera.enabled = false;
            }

            if (audioListener != null)
            {
                audioListener.enabled = false;
            }
        }

        private void Start()
        {
            local = PhotonNetwork.InRoom && photonView.IsMine && photonView.OwnerActorNr == PhotonNetwork.LocalPlayer.ActorNumber;

            rounds = RoundManager.Active;

            if (!ValidateConfiguration())
            {
                return;
            }

            ConfigurePhysics();
            ConfigureCamera();

            IsInitialized = true;

            rounds.StateChanged += ApplyRound;

            ApplyRound();

            if (local)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void Update()
        {
            if (!IsInitialized || rounds == null)
            {
                return;
            }

            if (local && rounds.Phase == RoundPhase.Countdown && spawnedRound == rounds.RoundNumber && confirmedRound != spawnedRound)
            {
                ConfirmSpawn();
            }

            if (local && appliedPlay != CanControl)
            {
                ApplyRound();
            }
        }

        private void OnDestroy()
        {
            if (rounds != null)
            {
                rounds.StateChanged -= ApplyRound;
            }

            if (local)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private bool ValidateConfiguration()
        {
            if (rounds == null || lookPivot == null || playerCamera == null || audioListener == null)
            {
                Debug.LogError("Invalid ShooterPlayer configuration.", this);

                return false;
            }

            return true;
        }

        private void ConfigurePhysics()
        {
            body.useGravity = local;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        }

        private void ConfigureCamera()
        {
            playerCamera.enabled = local;
            audioListener.enabled = local;
        }

        private void ApplyRound()
        {
            if (rounds == null)
            {
                return;
            }

            int actor = photonView.OwnerActorNr;

            SetPresentation(IsPresent(actor));

            if (!local)
            {
                return;
            }

            if (ShouldRespawn(actor))
            {
                Respawn(actor);
            }

            SetMovement(CanControl);
        }

        private bool IsPresent(int actor)
        {
            if (!PhotonNetwork.InRoom || !rounds.IsAlive(actor))
            {
                return false;
            }

            if (rounds.Phase == RoundPhase.Countdown)
            {
                return true;
            }

            if (rounds.Phase != RoundPhase.Playing)
            {
                return false;
            }

            return local ? CanControl : rounds.CanActorPlay(actor);
        }

        private void SetPresentation(bool visible)
        {
            foreach (Collider item in colliders)
            {
                if (item != null)
                {
                    item.enabled = visible;
                }
            }

            foreach (Renderer item in renderers)
            {
                if (item != null)
                {
                    item.enabled = visible && !(local && hideLocalBody);
                }
            }
        }

        private bool ShouldRespawn(int actor)
        {
            if (!PhotonNetwork.InRoom || !rounds.IsAlive(actor) || spawnedRound == rounds.RoundNumber)
            {
                return false;
            }

            return rounds.Phase == RoundPhase.Countdown || rounds.Phase == RoundPhase.Playing;
        }

        private void Respawn(int actor)
        {
            if (!rounds.TryGetSpawn(actor, out Pose pose))
            {
                return;
            }

            ResetVelocity();

            body.position = pose.position;
            body.rotation = pose.rotation;

            lookPivot.localRotation = Quaternion.identity;

            spawnedRound = rounds.RoundNumber;

            if (rounds.Phase == RoundPhase.Countdown)
            {
                ConfirmSpawn();
            }
        }

        private void ConfirmSpawn()
        {
            if (confirmedRound == spawnedRound)
            {
                return;
            }

            if (rounds.UsesCombatHealth && !RoundCombatContext.IsResetConfirmed(photonView.OwnerActorNr, RoundCombatContext.MatchIndex, spawnedRound))
            {
                return;
            }

            if (rounds.ConfirmLocalSpawn(spawnedRound))
            {
                confirmedRound = spawnedRound;
            }
        }

        private void SetMovement(bool canPlay)
        {
            if (!canPlay)
            {
                ResetVelocity();
            }

            body.isKinematic = !canPlay;

            appliedPlay = canPlay;
        }

        private void ResetVelocity()
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        public bool TryTestElimination()
        {
            return local && rounds != null && rounds.ReportLocalElimination();
        }
    }
}