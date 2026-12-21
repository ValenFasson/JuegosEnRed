
using System;
using System.Linq;
using Photon.Pun;
using Photon.Realtime;
using Shooter.Rounds;
using Shooter.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;
using Hashtable = ExitGames.Client.Photon.Hashtable;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#endif

namespace Shooter.Flow
{
    public enum MatchFlowPhase
    {
        Lobby,
        LobbyCountdown,
        LoadingMap,
        InMatch,
        Results,
        Cleanup,
        Abort,
        LobbyCleanup,
        Reconnecting
    }

    public interface IMatchMapSelector
    {
        string GetMap(int zeroBasedMatchIndex);
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonShooterNetworkProvider))]
    public sealed class ShooterSceneFlow : MonoBehaviourPunCallbacks
    {
        private const string RevisionKey = "sf.rev";
        private const string StateKey = "sf.state";
        internal const string LobbyReadyKey = "sf.lobbyReady";
        internal const string LobbyCleanupKey = "sf.lobbyCleanup";

        internal const string MapReadyKey = "sf.mapReady";
        internal const string CleanupReadyKey = "sf.cleanReady";
        internal const string ReconnectReadyKey = "sf.reconnectReady";
        internal const string RejoinPendingKey = "sf.rejoinPending";

        private const string RoomTokenKey = "sf.roomToken";
        private const int ReconnectSeconds = 30;
        private const int ReservationMilliseconds = ReconnectSeconds * 1000;

        private const int MinimumPlayers = 2;
        private const int MaximumPlayers = 16;

        private const float TickInterval = 0.2f;

#if UNITY_EDITOR
        [Header("Scenes")]
        [SerializeField] private SceneAsset mainMenuSceneAsset;
        [SerializeField] private SceneAsset lobbySceneAsset;
        [SerializeField] private SceneAsset[] mapSceneAssets;
#endif

        [SerializeField] private MonoBehaviour mapSelector;

        [SerializeField, HideInInspector] private string mainMenuScene;
        [SerializeField, HideInInspector] private string lobbyScene;
        [SerializeField] private string skinSelectScene = "SkinSelect";
        [SerializeField, HideInInspector] private string[] mapScenes = Array.Empty<string>();

        [Header("Room")]
        [SerializeField] private string roomName = "Valen-Shooter-Flow";
        [SerializeField] private string gameVersion = "shooter-flow-7";
        [SerializeField] private int maxPlayers = 2;
        [SerializeField] private string nickname;
        [SerializeField] private bool useCombatHealth;

        [Header("Timing")]
        [SerializeField] private int lobbyCountdownSeconds = 15;
        [SerializeField] private int resultsSeconds = 8;
        [SerializeField] private int loadTimeoutSeconds = 60;

        private IShooterNetworkProvider network;

        private bool busy;
        private bool wantsMenu;
        private bool quitting;
        private bool priorRunInBackground;

        private float nextTick;
        private SceneLoadingOverlay loadingOverlay;
        private int displayedMatch = int.MinValue;
        private int checkedMatch = int.MinValue;
        private float localLoadDeadline;
        private float sceneSyncRetryAt;
        private string expectedScene;
        private string checkedScene;
        private int priorFrameRate;
        private AudioListener fallbackListener;
        private AudioListener localListener;

        private string userId;
        private string reconnectRoom;
        private string reconnectRegion;
        private string reconnectToken;
        private int reconnectMatch = -1;
        private float reconnectUntil;
        private bool rejoining;
        private bool localRejoinPending;
        private bool leaveSent;
        private bool reserveOnLeave;
        private float leaveDeadline;
        private string selectedRoom;

        public string Nickname => nickname;
        public string DefaultRoomName => roomName;

        public bool CanRequestLeave => !busy && !wantsMenu && PhotonNetwork.InRoom && SceneManager.GetActiveScene().name == TargetScene;
        // puede salir si no está ocupado, no quiere ir al menú, está en una sala y la escena activa es la escena objetivo.
        public bool CanReconnect => !busy && !PhotonNetwork.InRoom && !string.IsNullOrEmpty(reconnectRoom) && Time.realtimeSinceStartup < reconnectUntil;
        // puede reconectar si no está ocupado, no está en una sala, tiene una sala de reconexión válida y no ha expirado el tiempo de reconexión .
        public static ShooterSceneFlow Active { get; private set; }
        // propiedad estática que devuelve la instancia activa de ShooterSceneFlow. para con esta clase, solo puede haber una instancia activa a la vez.
        public string Status { get; private set; } = "Ready";

        public int MaxPlayers => maxPlayers;

        public bool IsBusy => busy;
        // solo afuera pueden leer el isBusy pero no modificar el busy pq es privado

        public bool UsesCombatHealth => useCombatHealth;

        public MatchFlowPhase Phase => TryRead(out Snapshot state) ? state.Phase : MatchFlowPhase.Lobby;

        public bool IsLobbyActive => TryRead(out Snapshot state) && IsLobbyPhase(state.Phase) && SceneManager.GetActiveScene().name == state.Scene;

        internal int Revision => TryRead(out Snapshot state) ? state.Revision : int.MinValue;

        public int MatchIndex => TryRead(out Snapshot state) ? state.MatchIndex : -1;

        public string TargetScene => TryRead(out Snapshot state) ? state.Scene : string.Empty;

        public bool MatchAborted => TryRead(out Snapshot state) && state.Aborted;

        public bool CanRunRounds => TryRead(out Snapshot state) && state.Phase == MatchFlowPhase.InMatch && SceneManager.GetActiveScene().name == state.Scene && HasEnoughActivePlayers() && !IsLocalRejoinPending && !HasReconnectPending();

        internal bool IsLocalRejoinPending => localRejoinPending || (PhotonNetwork.InRoom && IsRejoinPending(PhotonNetwork.LocalPlayer));

        internal bool CanMoveWhileWaiting => !busy && !wantsMenu && TryRead(out Snapshot state) && IsStartedMatch(state.Phase) && (state.Phase != MatchFlowPhase.Reconnecting || !Expired(state)) && SceneManager.GetActiveScene().name == state.Scene && !HasEnoughActivePlayers() && !IsLocalRejoinPending && RoundManager.IsReady(PhotonNetwork.LocalPlayer) && HasAck(PhotonNetwork.LocalPlayer, MapReadyKey, state.MatchIndex);

        internal static bool IsRejoinPending(Player player)
        {
            return player.CustomProperties.TryGetValue(RejoinPendingKey, out object value) && value is bool pending && pending;
            // devuelve true si el jugador tiene la propiedad personalizada RejoinPendingKey establecida en true, lo que indica que está pendiente de reconexión.
        }

        private static bool HasEnoughActivePlayers()
        {
            if (!PhotonNetwork.InRoom)
            {
                return false;
            }

            int activePlayers = 0;

            foreach (Player player in PhotonNetwork.CurrentRoom.Players.Values)
            {
                if (!player.IsInactive && ++activePlayers >= MinimumPlayers) 
                    // true si llega al minimo de players activos necesarios. 
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasReconnectPending()
        {
            return PhotonNetwork.InRoom && PhotonNetwork.PlayerList.Any(player => player.IsInactive || IsRejoinPending(player));
        }

        public float SecondsRemaining => GetRemainingSeconds();

        private readonly struct Snapshot
        // estructura de datos inmutable que representa el estado de la partida en un momento dado.
        {
            public readonly int Revision;
            public readonly int MatchIndex;
            public readonly int Deadline;

            public readonly MatchFlowPhase Phase;

            public readonly string Scene;
            public readonly string PendingMap;

            public readonly bool Aborted;

            public Snapshot(int revision, MatchFlowPhase phase, int index, string scene, int deadline, string pendingMap = "", bool aborted = false)
            {
                Revision = revision;
                Phase = phase;
                MatchIndex = index;
                Scene = scene;
                Deadline = deadline;
                PendingMap = pendingMap;
                Aborted = aborted;
            }
        }

        private void OnValidate()
        {
            ClampSettings();
            // settings para asegurarse que los valores de configuracion estan dentro de sus limites. en su Clamp. 
            // para asi validar
        }

        private void ClampSettings()
        {
            maxPlayers = Mathf.Clamp(maxPlayers, MinimumPlayers, MaximumPlayers);

            lobbyCountdownSeconds = Mathf.Clamp(lobbyCountdownSeconds, 1, 60);
            resultsSeconds = Mathf.Clamp(resultsSeconds, 1, 60);
            loadTimeoutSeconds = Mathf.Clamp(loadTimeoutSeconds, 10, 180);
        }

#if UNITY_EDITOR
        internal void BakeSceneNames()
        {
            mainMenuScene = mainMenuSceneAsset != null ? mainMenuSceneAsset.name : string.Empty;
            // si mainMenuSceneAsset es distinto de null, entonces mainMenuScene toma el nombre del asset, sino toma string vacio.
            // if (?) y (:) para separar el true y el false. 

            lobbyScene = lobbySceneAsset != null ? lobbySceneAsset.name : string.Empty;
            //idem de arriba pero para lobbySceneAsset
            mapScenes = mapSceneAssets != null
                ? mapSceneAssets.Select(scene => scene != null ? scene.name : string.Empty).ToArray()
                : Array.Empty<string>(); 
            // idem de arriba pero para mapSceneAssets, si es distinto de null, entonces toma el nombre de cada asset, sino toma un array vacio.

        }
#endif

        private void Awake()
        {
            if (Active != null && Active != this)
            {
                Destroy(gameObject);

                return;
            }

            ClampSettings();

#if UNITY_EDITOR
            BakeSceneNames();
#endif

            Active = this;

            network = GetComponent<PhotonShooterNetworkProvider>();

            DontDestroyOnLoad(gameObject);

            gameObject.AddComponent<ShooterBackgroundMusic>();

            loadingOverlay = gameObject.AddComponent<SceneLoadingOverlay>();

            fallbackListener = gameObject.AddComponent<AudioListener>();
            fallbackListener.enabled = false;

            SceneManager.activeSceneChanged += OnActiveSceneChanged;

            priorRunInBackground = Application.runInBackground;

            Application.runInBackground = true;

            priorFrameRate = Application.targetFrameRate;
            Application.targetFrameRate = 60;

            userId = Guid.NewGuid().ToString("N");
        }

        public override void OnEnable()
        {
            base.OnEnable();

            if (network == null)
            {
                return;
            }

            network.ConnectedToMaster += HandleConnectedToMaster;
            network.JoinedRoom += HandleJoinedRoom;
            network.JoinFailed += HandleJoinFailed;
            network.CreateFailed += HandleCreateFailed;
            network.LeftRoom += HandleLeftRoom;
            network.Disconnected += HandleDisconnected;
        }

        public override void OnDisable()
        {
            if (network != null)
            {
                network.ConnectedToMaster -= HandleConnectedToMaster;
                network.JoinedRoom -= HandleJoinedRoom;
                network.JoinFailed -= HandleJoinFailed;
                network.CreateFailed -= HandleCreateFailed;
                network.LeftRoom -= HandleLeftRoom;
                network.Disconnected -= HandleDisconnected;
            }

            base.OnDisable();
        }

        private void OnActiveSceneChanged(Scene previous, Scene current)
        {
            UpdateAudioListener();
        }

        internal void SetLocalListener(AudioListener listener)
        {
            localListener = listener;

            UpdateAudioListener();
        }

        private void UpdateAudioListener()
        {
            if (fallbackListener != null)
            {
                string activeScene = SceneManager.GetActiveScene().name;
                fallbackListener.enabled = localListener == null && activeScene != mainMenuScene && activeScene != skinSelectScene;
            }
        }

        private void Update()
        {
            if (wantsMenu)
            {
                ContinueLeaving();

                return;
            }

            RefreshLoadingOverlay();

            RememberMatch();

            if (!CanUpdate())
            {
                return;
            }

            nextTick = Time.unscaledTime + TickInterval;

            if (!TryRead(out Snapshot state))
            {
                return;
            }

            if (state.Phase == MatchFlowPhase.Abort)
            {
                if (!Status.StartsWith("Invalid map") && !Status.Contains("timed out") && !Status.Contains("was not loaded"))
                {
                    Status = "Match interrupted.";
                }

                BeginLeaving(false, Status);

                return;
            }

            if (state.Phase == MatchFlowPhase.Reconnecting)
            {
                localRejoinPending = false;
            }

            bool inTargetScene = SceneManager.GetActiveScene().name == state.Scene;

            if (expectedScene != state.Scene)
            {
                expectedScene = state.Scene;

                sceneSyncRetryAt = Time.realtimeSinceStartup + 2f;
            }

            if (!ValidateLocalMap(state, inTargetScene))
            {
                return;
            }

            UpdateLocalState(state, inTargetScene);

            if (!PhotonNetwork.IsMasterClient)
            {
                if (!inTargetScene && Time.realtimeSinceStartup >= sceneSyncRetryAt)
                {
                    sceneSyncRetryAt = Time.realtimeSinceStartup + 5f;

                    if (!CanLoad(state.Scene))
                    {
                        FailMapLoad($"Invalid map {state.Scene}: scene missing from Build Profiles.");

                        return;
                    }

                    PhotonNetwork.LoadLevel(state.Scene);
                }

                return;
            }

            UpdateRoomAvailability(state);

            if (!inTargetScene)
            {
                LoadTargetScene(state);

                return;
            }

            ProcessPhase(state);
        }

        private bool CanUpdate()
        {
            return Active == this && !wantsMenu && PhotonNetwork.InRoom && PhotonNetwork.IsMessageQueueRunning && Time.unscaledTime >= nextTick;
        }

        public void ConnectAndJoin()
        {
            ConnectAndJoin(nickname, roomName);
        }

        public void ConnectAndJoin(string playerName, string requestedRoom = null)
        {
            if (Active != this || busy || PhotonNetwork.InRoom)
            {
                return;
            }

            if (!ValidateConfiguration())
            {
                return;
            }

            if (PhotonNetwork.IsConnected)
            {
                SetError("A network session is already active.");

                return;
            }

            if (PhotonNetwork.PhotonServerSettings == null || string.IsNullOrWhiteSpace(PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime))
            {
                SetError("Configure the Photon AppId.");

                return;
            }

            string value = playerName?.Trim();

            if (string.IsNullOrWhiteSpace(value) || value.Length > 24 || value.Any(char.IsControl))
            {
                SetError("Ingresá un nombre de hasta 24 caracteres.");

                return;
            }

            string room = string.IsNullOrWhiteSpace(requestedRoom) ? roomName : requestedRoom.Trim();

            if (room.Length > 32 || room.Any(char.IsControl))
            {
                SetError("Ingresá una sala de hasta 32 caracteres.");

                return;
            }

            nickname = value;
            selectedRoom = room;

            ClearReconnect();

            rejoining = false;

            Connect();
        }

        public bool BeginSkinSelection(string playerName, string requestedRoom = null)
        {
            if (Active != this || busy || PhotonNetwork.InRoom ||
                SceneManager.GetActiveScene().name != mainMenuScene)
            {
                return false;
            }

            if (!ValidateConfiguration())
            {
                return false;
            }

            if (PhotonNetwork.IsConnected)
            {
                SetError("A network session is already active.");
                return false;
            }

            string value = playerName?.Trim();
            if (string.IsNullOrWhiteSpace(value) || value.Length > 24 || value.Any(char.IsControl))
            {
                SetError("Ingresá un nombre de hasta 24 caracteres.");
                return false;
            }

            string room = string.IsNullOrWhiteSpace(requestedRoom) ? roomName : requestedRoom.Trim();
            if (room.Length > 32 || room.Any(char.IsControl))
            {
                SetError("Ingresá una sala de hasta 32 caracteres.");
                return false;
            }

            nickname = value;
            selectedRoom = room;
            ClearReconnect();
            rejoining = false;
            busy = true;
            wantsMenu = false;
            Status = "Elegí una skin para continuar.";

            UnlockCursor();
            loadingOverlay.SetVisible(false);
            SceneManager.LoadScene(skinSelectScene);
            return true;
        }

        public bool ContinueFromSkinSelection()
        {
            if (Active != this || !busy || PhotonNetwork.InRoom ||
                SceneManager.GetActiveScene().name != skinSelectScene)
            {
                return false;
            }

            string playerName = nickname;
            string room = selectedRoom;
            busy = false;
            ConnectAndJoin(playerName, room);
            return busy;
        }

        public void CancelSkinSelection()
        {
            if (Active != this || PhotonNetwork.InRoom ||
                SceneManager.GetActiveScene().name != skinSelectScene)
            {
                return;
            }

            busy = false;
            selectedRoom = null;
            Status = "Ready";
            UnlockCursor();
            SceneManager.LoadScene(mainMenuScene);
        }

        public void ReconnectToMatch()
        {
            if (!CanReconnect || Active != this || PhotonNetwork.IsConnected || !ValidateConfiguration())
            {
                return;
            }

            rejoining = true;

            Connect();
        }

        private void Connect()
        // inicia la conexión a Photon con los valores de configuración actuales.
        {
            PhotonNetwork.AutomaticallySyncScene = true;
            // sincroniza escena pq cuando el master cambia de escena, todos los clientes cambian de escena automáticamente.

            PhotonNetwork.AuthValues = new AuthenticationValues(userId);

            PhotonNetwork.NickName = nickname;
            // pone un nickname para el jugador local en PhotonNetwork.

            AppSettings settings = PhotonNetwork.PhotonServerSettings.AppSettings.CopyTo(new AppSettings());
                        // copia la configuración actual de PhotonServerSettings a un nuevo objeto AppSettings.En shooterSet
            settings.AppVersion = gameVersion;

            if (rejoining && !string.IsNullOrEmpty(reconnectRegion))
            {
                settings.FixedRegion = reconnectRegion;
            }

            wantsMenu = false;
            busy = true;

            Status = rejoining ? "Reconectando..." : "Connecting";

            displayedMatch = int.MinValue;
            checkedMatch = int.MinValue;
            checkedScene = null;
            expectedScene = null;
            // refreshea los datos al conectar, para que no queden datos de la partida anterior.

            loadingOverlay.SetVisible(true);

            if (!network.Connect(settings))
            {
                PhotonNetwork.AutomaticallySyncScene = false;

                loadingOverlay.SetVisible(false);

                rejoining = false;

                SetError("Connection request failed.");
            }
        }

        private bool ValidateConfiguration()
        {
            if (maxPlayers < MinimumPlayers || maxPlayers > MaximumPlayers || string.IsNullOrWhiteSpace(roomName) || string.IsNullOrWhiteSpace(gameVersion))
            {
                SetError("Invalid room configuration.");

                return false;
            }

            if (!CanLoad(mainMenuScene) || !CanLoad(skinSelectScene) || !CanLoad(lobbyScene) ||
                mainMenuScene == skinSelectScene || skinSelectScene == lobbyScene || mainMenuScene == lobbyScene)
            {
                SetError("Invalid menu or lobby scene.");

                return false;
            }

            if (mapScenes == null || mapScenes.Length == 0 || mapScenes.Distinct().Count() != mapScenes.Length)
            {
                SetError("Invalid map list.");

                return false;
            }

            foreach (string map in mapScenes)
            {
                if (!CanLoad(map) || map == mainMenuScene || map == skinSelectScene || map == lobbyScene)
                {
                    SetError($"Invalid map: {map}");

                    return false;
                }
            }

            if (mapSelector != null && mapSelector is not IMatchMapSelector)
            {
                SetError("Invalid map selector.");

                return false;
            }

            return true;
        }

        private void HandleConnectedToMaster()
        {
            if (wantsMenu)
            {
                ContinueLeaving();
                // continue leaving hace que si el jugador quiere ir al menú, se siga con el proceso de salir de la sala y volver al menú.
                return;
            }

            if (!busy || PhotonNetwork.InRoom)
            {
                return;
            }

            if (rejoining)
            {
                if (Time.realtimeSinceStartup >= reconnectUntil)
                    // si el tiempo desde desde q se inicio la reconexion supera el limite termina la reconeccion. 
                {
                    ClearReconnect();

                    ReturnAfterFailure("El tiempo de reconexión terminó.");

                    return;
                }

                if (!network.Rejoin(reconnectRoom))
                {
                    ReturnAfterFailure("No se pudo solicitar la reconexión.");
                }

                return;
            }

            if (!ResetLocalProperties())
            {
                ReturnAfterFailure("Player properties initialization failed.");
                // return after failure hace que si hay un error al inicializar las propiedades del jugador, se salga de la sala y se vuelva al menú.
                return;
            }

            JoinRoom(); // recien ahi puede unirse yipiii
        }

        private bool ResetLocalProperties()
        {
            if (!RoundManager.SetLocalReady(false))
            {
                return false;
            }

            Hashtable properties = new Hashtable
            {
                { LobbyReadyKey, int.MinValue },
                { LobbyCleanupKey, int.MinValue },
                { MapReadyKey, int.MinValue },
                { CleanupReadyKey, int.MinValue },
                { ReconnectReadyKey, int.MinValue },
                { RejoinPendingKey, false }
            };

            return PhotonNetwork.LocalPlayer.SetCustomProperties(properties);
            
        }

        private void JoinRoom()
        {
            Snapshot initial = new Snapshot(0, MatchFlowPhase.Lobby, -1, lobbyScene, 0);

            Hashtable properties = Encode(initial); 
            // el encode initial establece a la tabla de properties en estado inicial. 
            

            properties[RoomTokenKey] = Guid.NewGuid().ToString("N");
            // establece un token único para la sala. el "N" hace que el guid sea sin guiones. Cosas de Unity, clase GUID

            AddInitialRoundProperties(properties);
            // esta funcion agrega propiedades iniciales de la ronda a la tabla de properties.

            RoomOptions options = new RoomOptions
            {
                MaxPlayers = (byte)maxPlayers,
                IsOpen = true,
                IsVisible = true,
                CleanupCacheOnLeave = true,
                PlayerTtl = 0,
                EmptyRoomTtl = 0,
                BroadcastPropsChangeToAll = true,
                CustomRoomProperties = properties
            };

            Status = $"Joining {selectedRoom}";

            if (!network.JoinOrCreate(selectedRoom, options))
            {
                ReturnAfterFailure("Room request failed.");
            }
        }

        private void HandleJoinedRoom()
        {
            if (wantsMenu)
            {
                return;
            }

            Status = $"In room {PhotonNetwork.CurrentRoom.Name}";

            if (!ValidateRoom())
            {
                ReturnAfterFailure("Incompatible room configuration.");

                return;
            }

            if (rejoining)
            {
                if (Time.realtimeSinceStartup >= reconnectUntil || !HasEnoughActivePlayers() || !TryRead(out Snapshot state) || !IsStartedMatch(state.Phase) || (state.Phase == MatchFlowPhase.Reconnecting && Expired(state)) || state.MatchIndex != reconnectMatch || !PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoomTokenKey, out object token) || !Equals(token, reconnectToken))
                {
                    ClearReconnect();

                    rejoining = false;

                    ReturnAfterFailure("La partida anterior ya no está disponible.");

                    return;
                }

                localRejoinPending = true;

                Hashtable properties = new Hashtable
                {
                    { RejoinPendingKey, true },
                    { ReconnectReadyKey, int.MinValue }
                };

                if (!PhotonNetwork.LocalPlayer.SetCustomProperties(properties))
                {
                    ReturnAfterFailure("No se pudo preparar la reconexión.");

                    return;
                }

                rejoining = false;
            }

            busy = false;

            nextTick = 0f;
        }

        private bool ValidateRoom()
        {
            if (!TryRead(out Snapshot state))
            {
                return false;
            }

            if (!PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoundManager.CombatModeKey, out object mode) || mode is not bool combat || combat != useCombatHealth)
            {
                return false;
            }

            if (PhotonNetwork.CurrentRoom.MaxPlayers != maxPlayers)
            {
                return false;
            }

            return state.Scene == lobbyScene || mapScenes.Contains(state.Scene);
        }

        private bool ValidateLocalMap(Snapshot state, bool inTargetScene)
        {
            bool needsMap = state.Phase == MatchFlowPhase.LoadingMap || state.Phase == MatchFlowPhase.InMatch || state.Phase == MatchFlowPhase.Reconnecting;

            if (!needsMap)
            {
                checkedMatch = int.MinValue;
                checkedScene = null;

                return true;
            }

            if (checkedMatch != state.MatchIndex || checkedScene != state.Scene)
            {
                checkedMatch = state.MatchIndex;
                checkedScene = state.Scene;

                localLoadDeadline = Time.realtimeSinceStartup + loadTimeoutSeconds;
            }

            if (!inTargetScene)
            {
                if (Time.realtimeSinceStartup >= localLoadDeadline)
                {
                    FailMapLoad($"Scene {state.Scene} was not loaded in time.");

                    return false;
                }

                return true;
            }

            RoundManager rounds = RoundManager.Active;

            if (rounds == null || !rounds.isActiveAndEnabled || !rounds.TryGetComponent(out ShooterMatchSpawner spawner) || !spawner.isActiveAndEnabled || !rounds.HasValidSpawns || rounds.SpawnCapacity < MaxPlayers || rounds.UsesCombatHealth != UsesCombatHealth)
            {
                FailMapLoad($"Invalid map {state.Scene}: RoundManager, ShooterMatchSpawner, spawn capacity or combat mode.");

                return false;
            }

            bool localReady = rounds.HasState && HasAck(PhotonNetwork.LocalPlayer, MapReadyKey, state.MatchIndex) && RoundManager.IsReady(PhotonNetwork.LocalPlayer);

            if (!localReady && Time.realtimeSinceStartup >= localLoadDeadline)
            {
                FailMapLoad($"Player initialization timed out in {state.Scene}.");

                return false;
            }

            return true;
        }

        internal void FailMapLoad(string message)
        {
            ClearReconnect();

            if (PhotonNetwork.IsMasterClient && TryRead(out Snapshot state) && state.Phase == MatchFlowPhase.LoadingMap)
            {
                Debug.LogError(message, this);

                Status = message;

                Commit(state, MatchFlowPhase.Abort, state.MatchIndex, state.Scene, 0);

                return;
            }

            ReturnAfterFailure(message);
        }

        private void UpdateLocalState(Snapshot state, bool inTargetScene)
        {
            if (!inTargetScene)
            {
                return;
            }

            if (state.Phase == MatchFlowPhase.Results || state.Phase == MatchFlowPhase.Cleanup)
            {
                UnlockCursor();
            }
        }

        private void RefreshLoadingOverlay()
        {
            if (loadingOverlay == null || wantsMenu || !TryRead(out Snapshot state))
            {
                return;
            }

            if (SceneManager.GetActiveScene().name != state.Scene || state.Phase == MatchFlowPhase.LobbyCleanup || state.Phase == MatchFlowPhase.LoadingMap)
            {
                loadingOverlay.SetVisible(true);

                return;
            }

            if (IsLobbyPhase(state.Phase))
            {
                loadingOverlay.SetVisible(!HasAck(PhotonNetwork.LocalPlayer, LobbyReadyKey, state.MatchIndex));

                return;
            }

            if (state.Phase == MatchFlowPhase.Reconnecting)
            {
                bool ready = RoundManager.Active != null && RoundManager.Active.HasState && HasAck(PhotonNetwork.LocalPlayer, MapReadyKey, state.MatchIndex) && RoundManager.IsReady(PhotonNetwork.LocalPlayer) && !IsLocalRejoinPending;

                loadingOverlay.SetVisible(!ready);

                return;
            }

            if (state.Phase == MatchFlowPhase.InMatch && displayedMatch != state.MatchIndex)
            {
                RoundManager rounds = RoundManager.Active;

                if (rounds == null || !rounds.HasState || !HasAck(PhotonNetwork.LocalPlayer, MapReadyKey, state.MatchIndex) || !RoundManager.IsReady(PhotonNetwork.LocalPlayer) || (rounds.RoundNumber == 0 && rounds.Phase == RoundPhase.Waiting))
                {
                    loadingOverlay.SetVisible(true);

                    return;
                }

                displayedMatch = state.MatchIndex;
            }

            if (state.Phase == MatchFlowPhase.InMatch && RoundManager.Active != null)
            {
                RoundManager rounds = RoundManager.Active;

                if (rounds.RoundNumber == 1 && rounds.Phase == RoundPhase.Countdown && rounds.IsParticipant(PhotonNetwork.LocalPlayer.ActorNumber))
                {
                    loadingOverlay.SetFade(rounds.SecondsRemaining / rounds.CountdownDuration);

                    return;
                }
            }

            loadingOverlay.SetVisible(false);
        }

        private void UpdateRoomAvailability(Snapshot state)
        {
            if (IsLobbyPhase(state.Phase))
            {
                SetReservation(false);
            }

            bool waitingForReplacement = state.Phase == MatchFlowPhase.Reconnecting && !Expired(state) && !HasEnoughActivePlayers() && !HasReconnectPending();

            bool open = (IsLobbyPhase(state.Phase) && !(state.Phase == MatchFlowPhase.LobbyCountdown && Expired(state))) || (state.Phase == MatchFlowPhase.InMatch && !HasReconnectPending() && RoundManager.Active != null && RoundManager.Active.Phase != RoundPhase.MatchEnded) || waitingForReplacement;

            if (PhotonNetwork.CurrentRoom.IsOpen != open)
            {
                PhotonNetwork.CurrentRoom.IsOpen = open;
            }

            if (PhotonNetwork.CurrentRoom.IsVisible != open)
            {
                PhotonNetwork.CurrentRoom.IsVisible = open;
            }
        }

        private static void SetReservation(bool enabled)
        {
            int ttl = enabled ? ReservationMilliseconds : 0;

            Room room = PhotonNetwork.CurrentRoom;

            if (room.PlayerTtl != ttl)
            {
                room.PlayerTtl = ttl;
            }

            if (room.EmptyRoomTtl != 0)
            {
                room.EmptyRoomTtl = 0;
            }
        }

        private void ProcessPhase(Snapshot state)
        // switch de fases del juego, dependiendo de la fase actual se llama a la funcion correspondiente para procesar esa fase.

        {
            Player[] players = PhotonNetwork.PlayerList.Where(player => !player.IsInactive).ToArray();
            // si el jugador no esta inactivo, lo agrega al array de players.

            bool enoughPlayers = players.Length >= MinimumPlayers;

            switch (state.Phase)
            {
                case MatchFlowPhase.Lobby:
                    ProcessLobby(state, players, enoughPlayers);
                    break;

                case MatchFlowPhase.LobbyCountdown:
                    ProcessLobbyCountdown(state, players, enoughPlayers);
                    break;

                case MatchFlowPhase.LobbyCleanup:
                    ProcessLobbyCleanup(state, players, enoughPlayers);
                    break;

                case MatchFlowPhase.LoadingMap:
                    ProcessLoadingMap(state, players, enoughPlayers);
                    break;

                case MatchFlowPhase.InMatch:
                    ProcessMatch(state, enoughPlayers);
                    break;

                case MatchFlowPhase.Reconnecting:
                    ProcessReconnect(state, players, enoughPlayers);
                    break;

                case MatchFlowPhase.Results:
                    ProcessResults(state);
                    break;

                case MatchFlowPhase.Cleanup:
                    ProcessCleanup(state, players, enoughPlayers);
                    break;
            }
        }

        private void ProcessLobby(Snapshot state, Player[] players, bool enoughPlayers)
        {
            if (!enoughPlayers || !AllAcknowledged(players, LobbyReadyKey, state.MatchIndex))
            {
                return;
            }

            Commit(state, MatchFlowPhase.LobbyCountdown, state.MatchIndex, lobbyScene, Deadline(lobbyCountdownSeconds), state.PendingMap);
            // El commit cambia el estado de la partida a LobbyCountdown, con el tiempo limite de lobbyCountdownSeconds y el mapa pendiente.
        }

        private void ProcessLobbyCountdown(Snapshot state, Player[] players, bool enoughPlayers)
        {
            if (!enoughPlayers || !AllAcknowledged(players, LobbyReadyKey, state.MatchIndex))
            {
                Commit(state, MatchFlowPhase.Lobby, state.MatchIndex, lobbyScene, 0, state.PendingMap);

                return;
            }

            if (!Expired(state))
            {
                return;
            }

            string map = string.IsNullOrEmpty(state.PendingMap) ? SelectMap(state.MatchIndex + 1) : state.PendingMap;

            Commit(state, MatchFlowPhase.LobbyCleanup, state.MatchIndex, lobbyScene, Deadline(loadTimeoutSeconds), map);
        }

        private void ProcessLobbyCleanup(Snapshot state, Player[] players, bool enoughPlayers)
        {
            if (!AllAcknowledged(players, LobbyCleanupKey, state.Revision))
            {
                if (Expired(state))
                {
                    Commit(state, MatchFlowPhase.Abort, state.MatchIndex, state.Scene, 0);
                }

                return;
            }

            if (!enoughPlayers)
            {
                Commit(state, MatchFlowPhase.Lobby, state.MatchIndex, lobbyScene, 0, state.PendingMap);

                return;
            }

            BeginMatch(state, state.PendingMap);
        }

        private void ProcessLoadingMap(Snapshot state, Player[] players, bool enoughPlayers)
        {
            if (!enoughPlayers)
            {
                Commit(state, MatchFlowPhase.Cleanup, state.MatchIndex, state.Scene, Deadline(loadTimeoutSeconds), aborted: true);

                return;
            }

            RoundManager rounds = RoundManager.Active;

            bool allReady = players.All(player => HasAck(player, MapReadyKey, state.MatchIndex) && RoundManager.IsReady(player));

            if (rounds != null && rounds.HasState && allReady)
            {
                SetReservation(true);

                Commit(state, MatchFlowPhase.InMatch, state.MatchIndex, state.Scene, 0);

                return;
            }

            if (Expired(state))
            {
                string pending = string.Join(", ", players.Where(player => !HasAck(player, MapReadyKey, state.MatchIndex) || !RoundManager.IsReady(player)).Select(player => player.ActorNumber.ToString()));

                Debug.LogError($"Map {state.Scene} initialization timed out. Pending actors: {pending}", this);

                Status = $"Map {state.Scene} initialization timed out.";

                Commit(state, MatchFlowPhase.Abort, state.MatchIndex, state.Scene, 0);
            }
        }

        private void ProcessMatch(Snapshot state, bool enoughPlayers)
        {
            RoundManager rounds = RoundManager.Active;

            if (rounds != null && rounds.Phase == RoundPhase.MatchEnded)
            {
                if (rounds.ReplayRemaining > 0) return;
                Commit(state, MatchFlowPhase.Results, state.MatchIndex, state.Scene, Deadline(resultsSeconds));

                return;
            }

            if (!enoughPlayers || IsLocalRejoinPending || HasReconnectPending())
            {
                Commit(state, MatchFlowPhase.Reconnecting, state.MatchIndex, state.Scene, Deadline(ReconnectSeconds));
            }
        }

        private void ProcessReconnect(Snapshot state, Player[] players, bool enoughPlayers)
        {
            if (Expired(state))
            {
                Commit(state, MatchFlowPhase.Results, state.MatchIndex, state.Scene, Deadline(resultsSeconds), aborted: true);

                return;
            }

            if (!enoughPlayers || HasReconnectPending() || !AllAcknowledged(players, ReconnectReadyKey, state.Revision))
            {
                return;
            }

            Commit(state, MatchFlowPhase.InMatch, state.MatchIndex, state.Scene, 0);
        }

        private void ProcessResults(Snapshot state)
        {
            if (!Expired(state))
            {
                return;
            }

            Commit(state, MatchFlowPhase.Cleanup, state.MatchIndex, state.Scene, Deadline(loadTimeoutSeconds), aborted: state.Aborted);
        }

        private void ProcessCleanup(Snapshot state, Player[] players, bool enoughPlayers)
        {
            if (!AllAcknowledged(players, CleanupReadyKey, state.MatchIndex))
            {
                if (Expired(state))
                {
                    Commit(state, MatchFlowPhase.Abort, state.MatchIndex, state.Scene, 0);
                }

                return;
            }

            if (!enoughPlayers || state.Aborted)
            {
                Commit(state, MatchFlowPhase.Lobby, state.MatchIndex, lobbyScene, 0);

                return;
            }

            string nextMap = SelectMap(state.MatchIndex + 1);

            if (nextMap == state.Scene)
            {
                Commit(state, MatchFlowPhase.Lobby, state.MatchIndex, lobbyScene, 0, nextMap);

                return;
            }

            BeginMatch(state, nextMap);
        }

        private string SelectMap(int index)
        {
            if (mapSelector is IMatchMapSelector selector)
            {
                try
                {
                    string selected = selector.GetMap(index);

                    if (mapScenes.Contains(selected) && CanLoad(selected))
                    {
                        return selected;
                    }

                    Debug.LogWarning("Invalid LiveOps map. Using fallback.", this);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning(exception.Message, this);
                }
            }

            return mapScenes[Math.Max(0, index) % mapScenes.Length];
        }

        private void BeginMatch(Snapshot state, string map)
        {
            if (!mapScenes.Contains(map) || !CanLoad(map))
            {
                Commit(state, MatchFlowPhase.Abort, state.MatchIndex, state.Scene, 0);

                return;
            }

            Commit(state, MatchFlowPhase.LoadingMap, state.MatchIndex + 1, map, Deadline(loadTimeoutSeconds), resetRounds: true);
        }

        private void LoadTargetScene(Snapshot state)
        {
            loadingOverlay.SetVisible(true);

            if ((state.Phase == MatchFlowPhase.LoadingMap || state.Phase == MatchFlowPhase.Cleanup) && Expired(state))
            {
                Commit(state, MatchFlowPhase.Abort, state.MatchIndex, state.Scene, 0);

                return;
            }

            if (!CanLoad(state.Scene))
            {
                Commit(state, MatchFlowPhase.Abort, state.MatchIndex, state.Scene, 0);

                return;
            }

            PhotonNetwork.LoadLevel(state.Scene);
        }

        private void Commit(Snapshot current, MatchFlowPhase phase, int index, string scene, int deadline, string pending = "", bool aborted = false, bool resetRounds = false)
        {
            if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
            {
                return;
            }

            Hashtable expected = new Hashtable
            {
                { RevisionKey, current.Revision }
                // expected es un hashtable que contiene la revision actual del estado del juego.
                // Esto se usa para asegurarse de que el estado del juego no haya cambiado desde que se leyó por última vez.
            };

            Snapshot next = new Snapshot(current.Revision + 1, phase, index, scene, deadline, pending, aborted);

            Hashtable values = Encode(next);
            // values es un hashtable que contiene el nuevo estado del juego codificado. con el next que es el nuevo estado del juego en el hashtable values.
            // Esto se usa para actualizar el estado del juego en la sala de Photon.

            if (resetRounds || current.Phase == MatchFlowPhase.InMatch)
            {
                if (!PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoundManager.RevisionKey, out object revision))
                // si no se puede obtener la revision actual de las propiedades de la sala, no se puede actualizar el estado del juego y se retorna.
                {
                    return;
                }

                expected[RoundManager.RevisionKey] = revision;
                
            }

            if (resetRounds)

            {
                AddInitialRoundProperties(values);
                // esta funcion agrega propiedades iniciales de la ronda a la tabla de values,
                // para que cuando se actualice el estado del juego, se reinicien las propiedades de la ronda.
            }

            PhotonNetwork.CurrentRoom.SetCustomProperties(values, expected);
        }

        private void AddInitialRoundProperties(Hashtable properties)
        {
            Hashtable initial = RoundManager.InitialRoomProperties(useCombatHealth);

            foreach (object key in initial.Keys)
            {
                properties[key] = initial[key];
            }
        }

        private static Hashtable Encode(Snapshot state)
        {
            object[] data = { (int)state.Phase, state.MatchIndex, state.Scene, state.Deadline, state.PendingMap, state.Aborted };

            return new Hashtable
            {
                { RevisionKey, state.Revision },
                { StateKey, data }
            };
        }

        private static bool TryRead(out Snapshot state)
        {
            state = default;

            if (!PhotonNetwork.InRoom)
            {
                return false;
            }

            Hashtable properties = PhotonNetwork.CurrentRoom.CustomProperties;

            if (!properties.TryGetValue(RevisionKey, out object revisionValue) || revisionValue is not int revision)
            {
                return false;
            }

            if (!properties.TryGetValue(StateKey, out object raw) || raw is not object[] data || data.Length != 6)
            {
                return false;
            }

            if (data[0] is not int phase || !Enum.IsDefined(typeof(MatchFlowPhase), phase))
            {
                return false;
            }

            if (data[1] is not int index || data[2] is not string scene || data[3] is not int deadline || data[4] is not string pending || data[5] is not bool aborted)
            {
                return false;
            }

            state = new Snapshot(revision, (MatchFlowPhase)phase, index, scene, deadline, pending, aborted);

            return true;
        }

        public static bool GuardRoundWrite(Hashtable expected)
        {
            if (Active == null)
            {
                return true;
            }

            if (!TryRead(out Snapshot state) || state.Phase != MatchFlowPhase.InMatch || !Active.CanRunRounds)
            {
                return false;
            }

            expected[RevisionKey] = state.Revision;

            return true;
        }

        internal static bool Acknowledge(string key, int index)
        {
            if (!PhotonNetwork.InRoom)
            {
                return false;
            }

            Player player = PhotonNetwork.LocalPlayer;

            if (HasAck(player, key, index))
            {
                return true;
            }

            Hashtable properties = new Hashtable
            {
                { key, index }
            };

            return player.SetCustomProperties(properties);
            // le aplica las propiedades al jugador local, para que se pueda reconocer que el jugador ha recibido la información del estado del juego.
        }

        internal static bool HasAck(Player player, string key, int index)
        {
            return player.CustomProperties.TryGetValue(key, out object value) && value is int number && number == index;
            // esto devuelve true si el jugador tiene el ack del key con el index, sino devuelve false.
        }

        private static bool AllAcknowledged(Player[] players, string key, int index)
        {
            return players.All(player => HasAck(player, key, index));
            // esto devuelve true si todos los jugadores tienen el ack del key con el index, sino devuelve false. 
            // ack de acknoloedge es una confirmacion de que el jugador ha recibido la informacion del estado del juego.
        }

        private static bool IsLobbyPhase(MatchFlowPhase phase)
        {
            return phase == MatchFlowPhase.Lobby || phase == MatchFlowPhase.LobbyCountdown;
        }

        private static bool CanLoad(string scene)
        {
            return !string.IsNullOrWhiteSpace(scene) && Application.CanStreamedLevelBeLoaded(scene);
        }

        private static bool Expired(Snapshot state)
        {
            return unchecked(PhotonNetwork.ServerTimestamp - state.Deadline) >= 0;
        }

        private static int Deadline(int seconds)
        {
            return unchecked(PhotonNetwork.ServerTimestamp + seconds * 1000);
        }

        private float GetRemainingSeconds()
        {
            if (!TryRead(out Snapshot state))
            {
                return 0f;
            }

            if (state.Phase != MatchFlowPhase.Reconnecting && state.Phase != MatchFlowPhase.LobbyCountdown && state.Phase != MatchFlowPhase.LobbyCleanup && state.Phase != MatchFlowPhase.Results && state.Phase != MatchFlowPhase.LoadingMap && state.Phase != MatchFlowPhase.Cleanup)
            {
                return 0f;
            }

            return Mathf.Max(0f, unchecked(state.Deadline - PhotonNetwork.ServerTimestamp) / 1000f);
        }

        private static bool IsStartedMatch(MatchFlowPhase phase)
        {
            return phase == MatchFlowPhase.InMatch || phase == MatchFlowPhase.Reconnecting;
        }

        private void RememberMatch()
        {
            if (wantsMenu || rejoining || !TryRead(out Snapshot state))
            {
                return;
            }

            if (!IsStartedMatch(state.Phase))
            {
                ClearReconnect();

                return;
            }

            if (!PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoomTokenKey, out object token) || token is not string roomToken)
            {
                return;
            }

            reconnectRoom = PhotonNetwork.CurrentRoom.Name;
            reconnectRegion = PhotonNetwork.CloudRegion;
            reconnectToken = roomToken;
            reconnectMatch = state.MatchIndex;
            float remaining = state.Phase == MatchFlowPhase.Reconnecting ? Mathf.Clamp(unchecked(state.Deadline - PhotonNetwork.ServerTimestamp) / 1000f, 0f, ReconnectSeconds) : ReconnectSeconds;

            reconnectUntil = Time.realtimeSinceStartup + remaining;
        }

        private void ClearReconnect()
        {
            reconnectRoom = null;
            reconnectRegion = null;
            reconnectToken = null;
            reconnectMatch = -1;
            reconnectUntil = 0f;
        }

        public void LeaveToMenu()
        {
            if (wantsMenu)
            {
                return;
            }

            RememberMatch();

            bool reserve = HasEnoughActivePlayers() && !string.IsNullOrEmpty(reconnectRoom) && TryRead(out Snapshot state) && IsStartedMatch(state.Phase) && (state.Phase != MatchFlowPhase.Reconnecting || !Expired(state));

            if (!reserve)
            {
                ClearReconnect();
            }

            BeginLeaving(reserve, "Leaving room");
        }

        private void BeginLeaving(bool reserve, string message)
        {
            wantsMenu = true;
            busy = true;

            reserveOnLeave = reserve;
            leaveSent = false;
            leaveDeadline = Time.realtimeSinceStartup + 10f;

            Status = message;

            PhotonNetwork.AutomaticallySyncScene = false;

            UnlockCursor();

            ContinueLeaving();
        }

        private void ContinueLeaving()
        {
            if (!wantsMenu || network == null || !PhotonNetwork.IsMessageQueueRunning)
            {
                return;
            }

            ClientState state = network.State;

            if (state == ClientState.Disconnected || state == ClientState.PeerCreated)
            {
                OpenMenu();

                return;
            }

            if (state == ClientState.Disconnecting)
            {
                return;
            }

            bool expired = Time.realtimeSinceStartup >= leaveDeadline;

            if (state == ClientState.Joined && !leaveSent && !expired)
            {
                leaveSent = network.Leave(reserveOnLeave);

                if (leaveSent)
                {
                    return;
                }
            }

            if (!expired && (state == ClientState.Leaving || state == ClientState.DisconnectingFromGameServer || state == ClientState.ConnectingToMasterServer || state == ClientState.Authenticating))
            {
                return;
            }

            network.Disconnect();
        }

        private void ReturnAfterFailure(string message)
        {
            Debug.LogWarning(message, this);

            BeginLeaving(false, message);
        }

        private void OpenMenu()
        {
            loadingOverlay.SetVisible(false);

            Shooter.Chat.RoomTextChat.ClearSession();

            displayedMatch = int.MinValue;
            checkedMatch = int.MinValue;
            checkedScene = null;
            expectedScene = null;

            busy = false;
            wantsMenu = false;
            rejoining = false;
            localRejoinPending = false;
            leaveSent = false;
            reserveOnLeave = false;

            PhotonNetwork.AutomaticallySyncScene = false;

            UnlockCursor();

            if (CanLoad(mainMenuScene) && SceneManager.GetActiveScene().name != mainMenuScene)
            {
                SceneManager.LoadScene(mainMenuScene);
            }
        }

        private static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void SetError(string message)
        {
            Status = message;
            busy = false;

            Debug.LogWarning(message, this);
        }

        private void HandleJoinFailed(short code, string message)
        {
            if (!rejoining && code == ErrorCode.GameFull)
            {
                ReturnAfterFailure("La sala está llena.");

                return;
            }

            if (rejoining && (code == ErrorCode.GameDoesNotExist || code == ErrorCode.JoinFailedWithRejoinerNotFound))
            {
                ClearReconnect();

                ReturnAfterFailure("La partida anterior ya no está disponible.");

                return;
            }

            ReturnAfterFailure($"Join failed {code}: {message}");
        }

        private void HandleCreateFailed(short code, string message)
        {
            ReturnAfterFailure($"Create failed {code}: {message}");
        }

        private void HandleLeftRoom()
        {
            if (!wantsMenu)
            {
                Status = "Connection lost";

                wantsMenu = true;
                busy = true;
                leaveDeadline = Time.realtimeSinceStartup + 10f;
            }

            PhotonNetwork.AutomaticallySyncScene = false;
        }

        private void HandleDisconnected(DisconnectCause cause)
        {
            if (quitting)
            {
                return;
            }

            if (!wantsMenu)
            {
                Status = $"Disconnected: {cause}";
            }

            OpenMenu();
        }

        public override void OnMasterClientSwitched(Player newMaster)
        {
            nextTick = 0f;
        }

        public override void OnPlayerEnteredRoom(Player player)
        {
            nextTick = 0f;
        }

        public override void OnPlayerLeftRoom(Player player)
        {
            nextTick = 0f;
        }

        public override void OnRoomPropertiesUpdate(Hashtable changed)
        {
            RememberMatch();

            RefreshLoadingOverlay();

            nextTick = 0f;
        }

        public override void OnPlayerPropertiesUpdate(Player player, Hashtable changed)
        {
            nextTick = 0f;
        }

        private void OnApplicationQuit()
        {
            quitting = true;
        }

        private void OnDestroy()
        {
            if (Active != this)
            {
                return;
            }

            Active = null;

            SceneManager.activeSceneChanged -= OnActiveSceneChanged;

            Application.runInBackground = priorRunInBackground;
            Application.targetFrameRate = priorFrameRate;
        }
    }

#if UNITY_EDITOR
    public sealed class ShooterSceneFlowBuildProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null)
            {
                return;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                ShooterSceneFlow[] flows = root.GetComponentsInChildren<ShooterSceneFlow>(true);

                foreach (ShooterSceneFlow flow in flows)
                {
                    flow.BakeSceneNames();
                }
            }
        }
    }
#endif
}
