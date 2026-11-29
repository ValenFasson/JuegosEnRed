using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

/// <summary>
/// Small multiplayer bootstrap for the CounterLike player combat test scene.
/// Each client joins the same two-player room and Photon-instantiates its own avatar.
/// </summary>
public sealed class CounterLikeTestBootstrap : MonoBehaviourPunCallbacks
{
    private const string PlayerPrefabResourcePath = "Parcial2Player";

    [Header("Photon room")]
    [SerializeField] private string roomName = "CounterLike-Duel";
    [SerializeField] private string gameVersion = "CounterLike-Test-1";
    [SerializeField, Range(2, 8)] private byte maxPlayers = 2;
    [SerializeField] private bool connectOnStart = true;

    [Header("Spawn points")]
    [Tooltip("Use at least two points, one for each client. If empty, positions are generated around this object.")]
    [SerializeField] private Transform[] spawnPoints;
    [SerializeField, Min(1f)] private float fallbackSpawnSpacing = 4f;

    [Header("Debug")]
    [SerializeField] private bool showStatusOverlay = true;

    private bool connectionRequested;
    private bool roomRequestPending;
    private GameObject localPlayer;
    private string status = "Desconectado";

    private void Start()
    {
        if (connectOnStart)
            ConnectAndJoin();
    }

    public void ConnectAndJoin()
    {
        if (PhotonNetwork.InRoom)
        {
            status = $"En sala {PhotonNetwork.CurrentRoom.Name}";
            SpawnLocalPlayer();
            return;
        }

        connectionRequested = true;
        PhotonNetwork.GameVersion = gameVersion;
        PhotonNetwork.NickName = $"Counter-{Random.Range(1000, 9999)}";

        if (PhotonNetwork.IsConnectedAndReady)
        {
            JoinTestRoom();
            return;
        }

        if (PhotonNetwork.IsConnected)
        {
            status = "Conectando con Photon...";
            return;
        }

        status = "Iniciando conexión con Photon...";
        if (!PhotonNetwork.ConnectUsingSettings())
            status = "Photon no pudo iniciar la conexión.";
    }

    public override void OnConnectedToMaster()
    {
        if (connectionRequested)
            JoinTestRoom();
    }

    public override void OnJoinedRoom()
    {
        roomRequestPending = false;
        status = $"Sala {PhotonNetwork.CurrentRoom.Name}: " +
                 $"{PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers}";
        Debug.Log($"[CounterLike] {status}", this);
        SpawnLocalPlayer();
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        status = $"{newPlayer.NickName} entró. " +
                 $"Jugadores: {PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers}";
        Debug.Log($"[CounterLike] {status}", this);
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        if (PhotonNetwork.InRoom)
            status = $"{otherPlayer.NickName} salió. Jugadores: {PhotonNetwork.CurrentRoom.PlayerCount}";
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        roomRequestPending = false;
        status = $"No se pudo entrar a la sala ({returnCode}): {message}";
        Debug.LogWarning("[CounterLike] " + status, this);
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        roomRequestPending = false;
        status = $"No se pudo crear la sala ({returnCode}): {message}";
        Debug.LogWarning("[CounterLike] " + status, this);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        connectionRequested = false;
        roomRequestPending = false;
        localPlayer = null;
        status = $"Desconectado: {cause}";
        Debug.LogWarning("[CounterLike] " + status, this);
    }

    public override void OnLeftRoom()
    {
        localPlayer = null;
        status = "Fuera de la sala";
    }

    private void JoinTestRoom()
    {
        if (roomRequestPending || PhotonNetwork.InRoom)
            return;

        roomRequestPending = true;
        status = $"Entrando a {roomName}...";

        RoomOptions options = new RoomOptions
        {
            MaxPlayers = maxPlayers,
            IsOpen = true,
            IsVisible = false,
            CleanupCacheOnLeave = true
        };

        if (!PhotonNetwork.JoinOrCreateRoom(roomName, options, TypedLobby.Default))
        {
            roomRequestPending = false;
            status = "Photon no pudo encolar la entrada a la sala.";
        }
    }

    private void SpawnLocalPlayer()
    {
        if (!PhotonNetwork.InRoom || localPlayer != null)
            return;

        GetSpawnPose(out Vector3 position, out Quaternion rotation);
        localPlayer = PhotonNetwork.Instantiate(
            PlayerPrefabResourcePath,
            position,
            rotation
        );

        if (localPlayer == null)
        {
            status = $"No se pudo instanciar Resources/{PlayerPrefabResourcePath}.prefab";
            Debug.LogError("[CounterLike] " + status, this);
            return;
        }

        status = $"Jugador local creado. Actor #{PhotonNetwork.LocalPlayer.ActorNumber}";
        Debug.Log($"[CounterLike] {status}", this);
    }

    private void GetSpawnPose(out Vector3 position, out Quaternion rotation)
    {
        int actorIndex = Mathf.Max(0, PhotonNetwork.LocalPlayer.ActorNumber - 1);

        if (spawnPoints != null && spawnPoints.Length >= maxPlayers)
        {
            int spawnIndex = Mathf.Clamp(actorIndex, 0, spawnPoints.Length - 1);
            Transform spawn = spawnPoints[spawnIndex];
            int opponentIndex = (spawnIndex + 1) % spawnPoints.Length;
            Transform opponentSpawn = spawnPoints[opponentIndex];

            if (spawn != null && opponentSpawn != null)
            {
                position = spawn.position;
                Vector3 toOpponent = opponentSpawn.position - position;
                rotation = toOpponent.sqrMagnitude > 0.001f
                    ? Quaternion.LookRotation(toOpponent.normalized, Vector3.up)
                    : spawn.rotation;
                return;
            }
        }

        float side = actorIndex % 2 == 0 ? -1f : 1f;
        position = transform.position + Vector3.right * side * fallbackSpawnSpacing * 0.5f;
        Vector3 towardCenter = transform.position - position;
        rotation = Quaternion.LookRotation(towardCenter.normalized, Vector3.up);
    }

    private void OnGUI()
    {
        if (!showStatusOverlay)
            return;

        string roomStatus = PhotonNetwork.InRoom
            ? $"{PhotonNetwork.CurrentRoom.Name}  {PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers}"
            : status;

        GUI.Label(new Rect(12f, 12f, 520f, 28f), "CounterLike test: " + roomStatus);
    }
}
