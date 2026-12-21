using System.Linq;
using Photon.Pun;
using Shooter.Rounds;
using Shooter.Flow;
using UnityEngine;

namespace Shooter.Players
{
    [RequireComponent(typeof(PhotonView))]
    public sealed class ShooterPlayer : MonoBehaviourPun
    {
        [SerializeField] private Transform lookPivot;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;
        [SerializeField] private bool hideLocalBody = true;

        private Rigidbody body;
        private CharacterController character;
        private CapsuleCollider bodyCapsule;
        private PlayerMovement movement;
        private Collider[] colliders;
        private Renderer[] renderers;
        private RoundManager rounds;

        private bool local;
        private bool lobby;
        private bool appliedPlay;
        private bool appliedRoundAvailability;

        private int spawnedRound = -1;
        private int confirmedRound = -1;

        public bool IsInitialized { get; private set; }
        public static Camera LocalCamera { get; private set; }

        public bool IsLocal => local;
        public bool IsLobbyAvatar => lobby;

        private bool CanMoveWhileWaiting => !lobby && local && ShooterSceneFlow.Active != null && ShooterSceneFlow.Active.CanMoveWhileWaiting;

        public bool CanControl => IsInitialized && local && PhotonNetwork.InRoom && (lobby ? ShooterSceneFlow.Active != null && ShooterSceneFlow.Active.IsLobbyActive : rounds != null && (rounds.CanLocalPlay || CanMoveWhileWaiting));

        public int RoundNumber => rounds != null ? rounds.RoundNumber : 0;

        public Transform LookPivot => lookPivot;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            character = GetComponent<CharacterController>();
            bodyCapsule = GetComponent<CapsuleCollider>();
            movement = GetComponent<PlayerMovement>();

            colliders = GetComponentsInChildren<Collider>(true).Where(item => item.enabled && item != character).ToArray();
            renderers = GetComponentsInChildren<Renderer>(true).Where(item => item.enabled).ToArray();

            SetPresentation(false);

            if (body != null) body.isKinematic = true;
            if (character != null) character.enabled = false;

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

            lobby = photonView.InstantiationData is object[] data && data.Length == 1 && data[0] is string mode && mode == ShooterLobbySpawner.AvatarMode;

            rounds = lobby ? null : RoundManager.Active;

            if (!ValidateConfiguration())
            {
                return;
            }

            ConfigurePhysics();
            ConfigureCamera();

            IsInitialized = true;

            if (lobby)
            {
                SetPresentation(true);

                if (local)
                {
                    SetMovement(CanControl);
                }
            }
            else
            {
                rounds.StateChanged += ApplyRound;

                ApplyRound();
            }

            if (local && !ShooterFlowHud.IsLeaveOpen && !Shooter.Chat.RoomTextChat.IsEditing)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void Update()
        {
            if (!IsInitialized)
            {
                return;
            }

            if (lobby)
            {
                if (local && appliedPlay != CanControl)
                {
                    SetMovement(CanControl);
                }

                return;
            }

            if (rounds == null)
            {
                return;
            }

            if (local && rounds.Phase == RoundPhase.Countdown && spawnedRound == rounds.RoundNumber && confirmedRound != spawnedRound)
            {
                ConfirmSpawn();
            }

            bool roundAvailable = ShooterSceneFlow.Active == null || ShooterSceneFlow.Active.CanRunRounds;

            if (appliedRoundAvailability != roundAvailable || (local && appliedPlay != CanControl))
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
                if (LocalCamera == playerCamera) LocalCamera = null;

                if (audioListener != null)
                {
                    audioListener.enabled = false;
                }

                if (ShooterSceneFlow.Active != null)
                {
                    ShooterSceneFlow.Active.SetLocalListener(null);
                }

                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private bool ValidateConfiguration()
        {
            if ((!lobby && rounds == null) || lookPivot == null || playerCamera == null || audioListener == null)
            {
                Debug.LogError("Invalid ShooterPlayer configuration.", this);

                return false;
            }

            return true;
        }

        private void ConfigurePhysics()
        {
            if (body == null) return;
            body.useGravity = local && character == null;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        }

        private void ConfigureCamera()
        {
            playerCamera.enabled = local;
            if (local) LocalCamera = playerCamera;

            if (local && ShooterSceneFlow.Active != null)
            {
                ShooterSceneFlow.Active.SetLocalListener(audioListener);
            }

            audioListener.enabled = local;
        }

        private void ApplyRound()
        {
            if (rounds == null)
            {
                return;
            }

            appliedRoundAvailability = ShooterSceneFlow.Active == null || ShooterSceneFlow.Active.CanRunRounds;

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
            if (!PhotonNetwork.InRoom)
            {
                return false;
            }

            if (CanMoveWhileWaiting)
            {
                return true;
            }

            if (!rounds.IsAlive(actor))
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
                if (item != null && item != bodyCapsule)
                {
                    item.enabled = visible;
                }
            }

            // DefinitivePlayer keeps a root capsule as a remote body hitbox.
            // The local CharacterController handles collision while controlling it.
            if (bodyCapsule != null)
            {
                bodyCapsule.enabled = visible && !(local && CanControl && character != null);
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

            if (movement != null) movement.ResetAt(pose);
            else if (body != null) { body.position = pose.position; body.rotation = pose.rotation; }
            else transform.SetPositionAndRotation(pose.position, pose.rotation);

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

            if (character != null)
            {
                bool enable = local && canPlay;
                bool changed = character.enabled != enable;
                character.enabled = enable;
                if (changed && enable && movement != null) movement.IgnoreOwnColliders();
            }
            if (body != null) body.isKinematic = character != null || !canPlay;

            appliedPlay = canPlay;
        }

        private void ResetVelocity()
        {
            if (body != null && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        public bool TryTestElimination()
        {
            if (lobby)
            {
                return local && ShooterLobbySpawner.Active != null && ShooterLobbySpawner.Active.TryEliminate(this);
            }

            return local && rounds != null && rounds.ReportLocalElimination();
        }
    }
}
