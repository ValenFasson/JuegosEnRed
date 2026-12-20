using System;
using Photon.Pun;
using Shooter.Players;
using Shooter.Rounds;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shooter.Flow
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RoundManager))]
    public sealed class ShooterMatchSpawner : MonoBehaviour
    {
        private const float TickInterval = 0.2f;

        [SerializeField] private string playerPrefab = "DefinitivePlayer";

        private RoundManager rounds;
        private ShooterPlayer localAvatar;

        private int spawnedMatch = -2;
        private int cleanedMatch = -2;
        private bool clearedRejoinObjects;

        private bool failed;

        private float nextTick;
        private float initializationDeadline;

        private void Awake()
        {
            rounds = GetComponent<RoundManager>();
        }

        private void Update()
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (!CanUpdate(flow))
            {
                return;
            }

            nextTick = Time.unscaledTime + TickInterval;

            switch (flow.Phase)
            {
                case MatchFlowPhase.LoadingMap:
                case MatchFlowPhase.InMatch:
                    PrepareMatch(flow);
                    break;

                case MatchFlowPhase.Reconnecting:
                    PrepareReconnect(flow);
                    break;

                case MatchFlowPhase.Cleanup:
                    CleanupMatch(flow);
                    break;
            }
        }

        private bool CanUpdate(ShooterSceneFlow flow)
        {
            return !failed && flow != null && PhotonNetwork.InRoom && PhotonNetwork.IsMessageQueueRunning && SceneManager.GetActiveScene().name == flow.TargetScene && Time.unscaledTime >= nextTick;
        }

        private void PrepareMatch(ShooterSceneFlow flow)
        {
            if (flow.IsLocalRejoinPending)
            {
                return;
            }

            int match = flow.MatchIndex;

            if (spawnedMatch != match)
            {
                SpawnPlayer(flow);

                return;
            }

            if (localAvatar == null || !localAvatar.IsInitialized)
            {
                if (Time.realtimeSinceStartup >= initializationDeadline)
                {
                    Abort(flow, "Player initialization timed out.");
                }

                return;
            }

            if (!ShooterSceneFlow.HasAck(PhotonNetwork.LocalPlayer, ShooterSceneFlow.MapReadyKey, match) || !RoundManager.IsReady(PhotonNetwork.LocalPlayer))
            {
                ConfirmPlayerReady(match);
            }
        }

        private void PrepareReconnect(ShooterSceneFlow flow)
        {
            if (spawnedMatch != flow.MatchIndex)
            {
                if (!clearedRejoinObjects)
                {
                    PhotonNetwork.DestroyPlayerObjects(PhotonNetwork.LocalPlayer.ActorNumber);

                    clearedRejoinObjects = true;

                    return;
                }

                SpawnPlayer(flow, true);

                return;
            }

            if (localAvatar == null || !localAvatar.IsInitialized)
            {
                return;
            }

            if (!RoundManager.IsReady(PhotonNetwork.LocalPlayer) || !ShooterSceneFlow.HasAck(PhotonNetwork.LocalPlayer, ShooterSceneFlow.MapReadyKey, flow.MatchIndex))
            {
                ConfirmPlayerReady(flow.MatchIndex);

                return;
            }

            if (ShooterSceneFlow.HasAck(PhotonNetwork.LocalPlayer, ShooterSceneFlow.ReconnectReadyKey, flow.Revision) && !ShooterSceneFlow.IsRejoinPending(PhotonNetwork.LocalPlayer))
            {
                return;
            }

            PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable
            {
                { ShooterSceneFlow.ReconnectReadyKey, flow.Revision },
                { ShooterSceneFlow.RejoinPendingKey, false }
            });
        }

        private void SpawnPlayer(ShooterSceneFlow flow, bool rejoining = false)
        {
            if (!ValidateConfiguration(flow))
            {
                return;
            }

            int actor = PhotonNetwork.LocalPlayer.ActorNumber;

            if (!rounds.TryGetSpawn(actor, out Pose pose))
            {
                Abort(flow, "No spawn available.");

                return;
            }

            if (!rejoining && !RoundManager.SetLocalReady(false))
            {
                return;
            }

            try
            {
                GameObject instance = PhotonNetwork.Instantiate(playerPrefab, pose.position, pose.rotation);

                localAvatar = instance != null ? instance.GetComponent<ShooterPlayer>() : null;
            }
            catch (Exception exception)
            {
                Abort(flow, exception.Message);

                return;
            }

            if (localAvatar == null)
            {
                Abort(flow, "Player instantiation failed.");

                return;
            }

            spawnedMatch = flow.MatchIndex;
            initializationDeadline = Time.realtimeSinceStartup + 10f;
        }

        private bool ValidateConfiguration(ShooterSceneFlow flow)
        {
            if (rounds == null || !rounds.HasValidSpawns || rounds.SpawnCapacity < flow.MaxPlayers || rounds.UsesCombatHealth != flow.UsesCombatHealth)
            {
                Abort(flow, "Invalid RoundManager configuration.");

                return false;
            }

            GameObject prefab = Resources.Load<GameObject>(playerPrefab);

            if (prefab == null || prefab.GetComponent<ShooterPlayer>() == null || prefab.GetComponent<PhotonView>() == null)
            {
                Abort(flow, $"Invalid network prefab: {playerPrefab}");

                return false;
            }

            return true;
        }

        private void ConfirmPlayerReady(int match)
        {
            if (!RoundManager.IsReady(PhotonNetwork.LocalPlayer))
            {
                RoundManager.SetLocalReady(true);

                return;
            }

            ShooterSceneFlow.Acknowledge(ShooterSceneFlow.MapReadyKey, match);
        }

        private void CleanupMatch(ShooterSceneFlow flow)
        {
            int match = flow.MatchIndex;

            if (cleanedMatch != match)
            {
                if (!RoundManager.SetLocalReady(false))
                {
                    return;
                }

                DestroyLocalPlayer();

                cleanedMatch = match;
            }

            if (RoundManager.IsReady(PhotonNetwork.LocalPlayer))
            {
                RoundManager.SetLocalReady(false);

                return;
            }

            ShooterSceneFlow.Acknowledge(ShooterSceneFlow.CleanupReadyKey, match);
        }

        private void DestroyLocalPlayer()
        {
            if (localAvatar == null)
            {
                return;
            }

            PhotonNetwork.Destroy(localAvatar.gameObject);

            localAvatar = null;
        }

        private void Abort(ShooterSceneFlow flow, string message)
        {
            failed = true;

            Debug.LogError(message, this);

            flow.FailMapLoad(message);
        }
    }
}