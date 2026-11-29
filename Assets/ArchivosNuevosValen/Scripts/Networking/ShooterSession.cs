using Photon.Pun;
using Photon.Realtime;
using Shooter.Rounds;
using UnityEngine;

namespace Shooter.Networking
{
    // Temporary connection harness for a single test scene, not the final lobby.
    [DisallowMultipleComponent]
    public sealed class ShooterSession : MonoBehaviourPunCallbacks
    {
        [SerializeField] private RoundManager rounds;
        [SerializeField] private string roomName = "Valen-ShooterTest-v4";
        [SerializeField] private string gameVersion = "shooter-dev-4";
        [SerializeField, Range(2, 16)] private int maxPlayers = 4;
        [SerializeField] private string nickname;
        // INTEGRATION: final lobby should initialize room properties through
        // RoundManager.InitialRoomProperties and manage avatar readiness/spawning.
        // This bootstrap deliberately does not load maps or call Remote Config.
        [SerializeField] private string playerPrefab = "ShooterPlayer";
        private bool joining;
        private bool attempted;
        private bool ownsConnection;
        private bool quitting;
        private bool previousRunInBackground;
        private GameObject localPlayer;
        public string Status { get; private set; } = "Waiting";

        private void Start()
        {
            GameObject prefab = Resources.Load<GameObject>(playerPrefab);
            if (rounds == null || !rounds.HasValidSpawns || maxPlayers < 2 || maxPlayers > rounds.SpawnCapacity || prefab == null ||
                prefab.GetComponent<Shooter.Players.ShooterPlayer>() == null ||
                (rounds.UsesCombatHealth && prefab.GetComponent<IRoundCombatHealth>() == null))
            {
                Status = "Configure RoundManager, spawn points and player prefab. Combat mode requires the combat-owned IRoundCombatHealth implementation; use test mode until the combat owner integrates it.";
                Debug.LogError(Status, this);
                return;
            }
            if (PhotonNetwork.IsConnected)
            {
                Status = "Open the test scene before connecting to Photon.";
                Debug.LogError(Status, this);
                return;
            }
            if (PhotonNetwork.PhotonServerSettings == null ||
                string.IsNullOrWhiteSpace(PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime))
            {
                Status = "Configure AppId PUN in PhotonServerSettings.";
                Debug.LogError(Status, this);
                return;
            }
            previousRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            PhotonNetwork.AutomaticallySyncScene = false;
            // PUN 2.55 ConnectUsingSettings overwrites GameVersion from AppSettings.
            // Copy the existing connection config without modifying the shared asset.
            AppSettings settings = PhotonNetwork.PhotonServerSettings.AppSettings.CopyTo(new AppSettings());
            settings.AppVersion = gameVersion;
            PhotonNetwork.NickName = string.IsNullOrWhiteSpace(nickname) ?
                "Player-" + Random.Range(1000, 10000) : nickname.Trim();
            Status = "Connecting";
            ownsConnection = PhotonNetwork.ConnectUsingSettings(settings);
            if (!ownsConnection)
            {
                Application.runInBackground = previousRunInBackground;
                Status = "Connection request failed";
            }
        }

        public override void OnConnectedToMaster()
        {
            if (!ownsConnection || joining || attempted || PhotonNetwork.InRoom) return;
            RoundManager.SetLocalReady(false);
            attempted = true;
            joining = true;
            Status = "Joining " + roomName;
            if (!PhotonNetwork.JoinOrCreateRoom(roomName, new RoomOptions
                {
                    MaxPlayers = (byte)maxPlayers, CleanupCacheOnLeave = true,
                    PlayerTtl = 0, EmptyRoomTtl = 0, BroadcastPropsChangeToAll = true,
                    CustomRoomProperties = RoundManager.InitialRoomProperties(rounds.UsesCombatHealth)
                }, TypedLobby.Default))
            {
                joining = false;
                Status = "Join request failed";
            }
        }

        public override void OnJoinedRoom()
        {
            if (!ownsConnection) return;
            joining = false;
            Status = "In room " + PhotonNetwork.CurrentRoom.Name;
            if (localPlayer != null) return;
            rounds.ReadState();
            if (!rounds.HasState || !RoundManager.SetLocalReady(false))
            {
                AbortJoin("Room state incompatible or readiness initialization failed.");
                return;
            }
            if (!rounds.TryGetSpawn(PhotonNetwork.LocalPlayer.ActorNumber, out Pose pose))
            {
                AbortJoin("No spawn available");
                return;
            }
            localPlayer = PhotonNetwork.Instantiate(playerPrefab, pose.position, pose.rotation);
            if (localPlayer == null || !localPlayer.TryGetComponent<Shooter.Players.ShooterPlayer>(out var player))
            {
                AbortJoin("ShooterPlayer prefab is missing its player component.");
                return;
            }
            StartCoroutine(ConfirmPlayerReady(player));
        }

        private System.Collections.IEnumerator ConfirmPlayerReady(Shooter.Players.ShooterPlayer player)
        {
            // Start runs before the next frame: do not start a round with an unconfigured avatar.
            yield return null;
            if (!PhotonNetwork.InRoom) yield break;
            if (player == null || !player.IsInitialized || !RoundManager.SetLocalReady(true))
                AbortJoin("Player initialization failed.");
        }

        private void AbortJoin(string message)
        {
            Status = message;
            Debug.LogError(message, this);
            PhotonNetwork.LeaveRoom(false);
        }

        private void OnApplicationQuit() => quitting = true;

        private void OnDestroy()
        {
            if (!ownsConnection) return;
            Application.runInBackground = previousRunInBackground;
            if (!quitting && PhotonNetwork.IsConnected) PhotonNetwork.Disconnect();
        }

        public override void OnJoinRoomFailed(short code, string message)
        { joining = false; Status = message; Debug.LogError(message, this); }
        public override void OnCreateRoomFailed(short code, string message)
        { joining = false; Status = message; Debug.LogError(message, this); }
        public override void OnDisconnected(DisconnectCause cause)
        { joining = false; localPlayer = null; Status = cause.ToString(); }
        public override void OnLeftRoom()
        { joining = false; localPlayer = null; Status = "Left room"; }
    }
}
