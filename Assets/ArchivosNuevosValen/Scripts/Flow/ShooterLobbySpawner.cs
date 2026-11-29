using System;
using System.Linq;
using Photon.Pun;
using Shooter.Players;
using UnityEngine;

namespace Shooter.Flow
{
    [DisallowMultipleComponent]
    public sealed class ShooterLobbySpawner : MonoBehaviour
    {
        internal const string AvatarMode = "Lobby";

        [SerializeField] private string playerPrefab = "DefinitivePlayer";
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField, Min(0f)] private float respawnDelay = 3f;
        [SerializeField, Min(1f)] private float fallDistance = 20f;

        private ShooterPlayer localAvatar;

        private int lastSpawn = -1;
        private int cleanedRevision = int.MinValue;

        private float respawnAt;
        private float initializationDeadline;
        private float deathHeight;

        private bool failed;

        public static ShooterLobbySpawner Active { get; private set; }

        private void Awake()
        {
            Active = this;
        }

        private void OnDestroy()
        {
            if (Active == this)
            {
                Active = null;
            }
        }

        private void Update()
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (failed || flow == null || !PhotonNetwork.InRoom || !PhotonNetwork.IsMessageQueueRunning)
            {
                return;
            }

            if (flow.Phase == MatchFlowPhase.LobbyCleanup)
            {
                Cleanup(flow);

                return;
            }

            if (!flow.IsLobbyActive)
            {
                return;
            }

            if (localAvatar == null)
            {
                if (Time.unscaledTime >= respawnAt)
                {
                    Spawn(flow);
                }

                return;
            }

            if (!localAvatar.IsInitialized)
            {
                if (Time.unscaledTime >= initializationDeadline)
                {
                    Fail(flow, "Lobby avatar initialization failed.");
                }

                return;
            }

            if (localAvatar.transform.position.y < deathHeight)
            {
                TryEliminate(localAvatar);

                return;
            }

            if (!ShooterSceneFlow.HasAck(PhotonNetwork.LocalPlayer, ShooterSceneFlow.LobbyReadyKey, flow.MatchIndex))
            {
                ShooterSceneFlow.Acknowledge(ShooterSceneFlow.LobbyReadyKey, flow.MatchIndex);
            }
        }

        private void Spawn(ShooterSceneFlow flow)
        {
            GameObject prefab = Resources.Load<GameObject>(playerPrefab);

            if (spawnPoints == null || spawnPoints.Length < flow.MaxPlayers || spawnPoints.Any(point => point == null) || spawnPoints.Distinct().Count() != spawnPoints.Length || prefab == null || prefab.GetComponent<ShooterPlayer>() == null || prefab.GetComponent<PhotonView>() == null)
            {
                Fail(flow, "Invalid lobby spawn configuration.");

                return;
            }

            int index = SelectSpawn();

            Transform point = spawnPoints[index];

            try
            {
                GameObject instance = PhotonNetwork.Instantiate(playerPrefab, point.position, point.rotation, 0, new object[] { AvatarMode });

                localAvatar = instance != null ? instance.GetComponent<ShooterPlayer>() : null;
            }
            catch (Exception exception)
            {
                Fail(flow, exception.Message);

                return;
            }

            if (localAvatar == null)
            {
                Fail(flow, "Lobby spawn failed.");

                return;
            }

            lastSpawn = index;
            deathHeight = point.position.y - fallDistance;

            initializationDeadline = Time.unscaledTime + 10f;
        }

        private int SelectSpawn()
        {
            int start = lastSpawn < 0 ? (PhotonNetwork.LocalPlayer.ActorNumber - 1) % spawnPoints.Length : (lastSpawn + 1) % spawnPoints.Length;

            ShooterPlayer[] avatars = FindObjectsByType<ShooterPlayer>(FindObjectsSortMode.None);

            for (int offset = 0; offset < spawnPoints.Length; offset++)
            {
                int index = (start + offset) % spawnPoints.Length;

                if (index != lastSpawn && !avatars.Any(avatar => avatar.IsLobbyAvatar && (avatar.transform.position - spawnPoints[index].position).sqrMagnitude < 4f))
                {
                    return index;
                }
            }

            return start;
        }

        public bool TryEliminate(ShooterPlayer avatar)
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (avatar == null || avatar != localAvatar || flow == null || !flow.IsLobbyActive || !avatar.IsLocal)
            {
                return false;
            }

            DestroyLocalAvatar();

            respawnAt = Time.unscaledTime + respawnDelay;

            return true;
        }

        private void Cleanup(ShooterSceneFlow flow)
        {
            if (cleanedRevision != flow.Revision)
            {
                DestroyLocalAvatar();

                respawnAt = 0f;

                cleanedRevision = flow.Revision;
            }

            if (!ShooterSceneFlow.HasAck(PhotonNetwork.LocalPlayer, ShooterSceneFlow.LobbyReadyKey, int.MinValue))
            {
                ShooterSceneFlow.Acknowledge(ShooterSceneFlow.LobbyReadyKey, int.MinValue);

                return;
            }

            ShooterSceneFlow.Acknowledge(ShooterSceneFlow.LobbyCleanupKey, flow.Revision);
        }

        private void DestroyLocalAvatar()
        {
            if (localAvatar == null)
            {
                return;
            }

            PhotonNetwork.Destroy(localAvatar.gameObject);

            localAvatar = null;
        }

        private void Fail(ShooterSceneFlow flow, string message)
        {
            failed = true;

            Debug.LogError(message, this);

            flow.LeaveToMenu();
        }
    }
}
