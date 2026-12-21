
using System.Collections;
using Photon.Pun;
using Photon.Realtime;
using Shooter.Flow;
using Shooter.Players;
using Shooter.Rounds;
using UnityEngine;

namespace Shooter.Networking
{
    [DisallowMultipleComponent]
    public sealed class ShooterSession : MonoBehaviourPunCallbacks
    {
        
        [SerializeField] private RoundManager rounds;
        [SerializeField] private string roomName = "Valen-ShooterTest-v4";
        [SerializeField] private string gameVersion = "shooter-dev-4";
        [SerializeField] private int maxPlayers = 4;
        [SerializeField] private string nickname;
        [SerializeField] private string playerPrefab = "DefinitivePlayer";

        // Estados de la sesión
        private bool joining;
        private bool attempted;
        private bool ownsConnection;
        private bool quitting;
        private bool previousRunInBackground;

        // Referencias locales
        private GameObject localPlayer;
        private SceneLoadingOverlay loadingOverlay;

        // solo este script puede modificar el status, otros scripts solo pueden leerlo
        public string Status { get; private set; } = "Waiting";

        private void OnValidate()
        {
            //clamp para limitar el número de jugadores entre 2 y 16
            maxPlayers = Mathf.Clamp(maxPlayers, 2, 16);
        }

        private void Start()
        {

            // si no esta activo el flujo de la escena, deshabilitar este script para evitar conflictos
            if (ShooterSceneFlow.Active != null)
            {
                enabled = false;

                return;
            }

            // agregar el overlay de carga a la escena, este codigo
            // se ejecuta antes de que el jugador se conecte a la sala, para mostrar un mensaje de carga mientras se conecta
            loadingOverlay = gameObject.AddComponent<SceneLoadingOverlay>();

            maxPlayers = Mathf.Clamp(maxPlayers, 2, 16);

            if (!ValidateConfiguration()) // llamada a validar y si se completo continua con la conexion. 
            {
                return; 
            }

            loadingOverlay.SetVisible(true);

            Connect();
        }

        private bool ValidateConfiguration()  //trouble shooting, de los parametros de la sala y el jugador. 

        {
            GameObject prefab = Resources.Load<GameObject>(playerPrefab);

            if (ShooterSceneFlow.Active != null || PhotonNetwork.IsConnected) 
            {
                SetError("A network session is already active.");

                return false;
            }
            
            if (rounds == null || !rounds.HasValidSpawns || maxPlayers > rounds.SpawnCapacity)
            {
                SetError("Invalid RoundManager configuration.");

                return false;
            }

            if (prefab == null || prefab.GetComponent<ShooterPlayer>() == null || prefab.GetComponent<PhotonView>() == null)
            {
                SetError("Invalid player prefab.");

                return false;
            }

            if (PhotonNetwork.PhotonServerSettings == null || string.IsNullOrWhiteSpace(PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime))
            {
                SetError("Configure the Photon AppId.");

                return false;
            }

            return true;
        }

        private void Connect()
        {
            previousRunInBackground = Application.runInBackground; // preguntar al profe pq se guarda el estado anterior antes de ponerlo en true. 

            Application.runInBackground = true; // Opcion de Unity para que el programa se siga ejecutando en segundo plano. 
            // importante para juegos online, ya que si el jugador cambia de ventana o minimiza el juego, la conexion no se pierde.

            PhotonNetwork.AutomaticallySyncScene = false;
            // deshabilitar la sincronizacion automatica de escenas, ya que el juego no tiene escenas sincronizadas entre jugadores.

            AppSettings settings = PhotonNetwork.PhotonServerSettings.AppSettings.CopyTo(new AppSettings());
            // establece los settings con la clase de photon, para que se pueda modificar sin afectar los settings originales. Por eso se copia como base AppSettings()

            settings.AppVersion = gameVersion;

            PhotonNetwork.NickName = string.IsNullOrWhiteSpace(nickname) ? $"Player-{Random.Range(1000, 10000)}" : nickname.Trim();
                        // asigna un nickname al jugador, si no se proporciona uno, se genera uno aleatorio.

            Status = "Connecting";
                        // actualizar el estado de la conexion.

            ownsConnection = PhotonNetwork.ConnectUsingSettings(settings);
            // queda en true si pudo conectar. 

            if (!ownsConnection)
            {
                Application.runInBackground = previousRunInBackground;
                                // restaurar el estado anterior de runInBackground si la conexion falla.

                SetError("Connection request failed.");
            }
        }

        public override void OnConnectedToMaster()
        {
            if (!ownsConnection || joining || attempted || PhotonNetwork.InRoom)
            // sale si esta en otro estado de conexion, si ya esta en una sala o si ya intento unirse a una sala.
            {
                return; 
            }

            if (!RoundManager.SetLocalReady(false)) // set local ready significa q el jugador no puso ready. 
            {
                SetError("Could not initialize player properties.");

                return;
            }

            JoinRoom();
        }

        private void JoinRoom()
        {
            attempted = true;
            joining = true;

            Status = $"Joining {roomName}"; // actualiza el estado de conexion. 

            RoomOptions options = new RoomOptions // crea una nueva instancia de RoomOptions para configurar la sala.
            {
                MaxPlayers = (byte)maxPlayers,
                CleanupCacheOnLeave = true,
                PlayerTtl = 0,
                EmptyRoomTtl = 0, // una vez arrancada la partida se agrega el ttl. asi esto funciona durante el juego y no en la sala de espera.
                BroadcastPropsChangeToAll = true,
                CustomRoomProperties = RoundManager.InitialRoomProperties(rounds.UsesCombatHealth)
            };

            if (!PhotonNetwork.JoinOrCreateRoom(roomName, options, TypedLobby.Default))
            {
                joining = false;

                SetError("Join request failed.");
            }
        }

        public override void OnJoinedRoom()
        {
            if (!ownsConnection)
            {
                SetError("Joined room without owning connection.");
                return;
            }

            joining = false;

            Status = $"In room {PhotonNetwork.CurrentRoom.Name}";

            if (localPlayer != null)
            {
                SetError("Local player already exists.");
                return;
            }

            rounds.ReadState(); // lee el estado de la ronda desde las propiedades de la sala y lo guarda en el RoundManager.

            if (!rounds.HasState || !RoundManager.SetLocalReady(false))
            {
                AbortJoin("Invalid room state.");

                return;
            }

            SpawnLocalPlayer(); // abajo esta la funcion
        }

        private void SpawnLocalPlayer()
        {
            int actor = PhotonNetwork.LocalPlayer.ActorNumber; // el actor number es para poder identificarlos en la sala

            if (!rounds.TryGetSpawn(actor, out Pose pose)) // try get spawn tb esta en round manager. 
                // esa funcion busca un spawn disponible. 
            {
                AbortJoin("No spawn available.");

                return;
            }

            localPlayer = PhotonNetwork.Instantiate(playerPrefab, pose.position, pose.rotation);

            if (localPlayer == null || !localPlayer.TryGetComponent(out ShooterPlayer player))
            {
                AbortJoin("Player initialization failed.");

                return;
            }

            StartCoroutine(ConfirmPlayerReady(player)); // confirma que el jugador esta listo
        }

        private IEnumerator ConfirmPlayerReady(ShooterPlayer player)
        {
            yield return null;

            if (!PhotonNetwork.InRoom)
            {
                yield break;
            }

            if (player == null || !player.IsInitialized || !RoundManager.SetLocalReady(true))
            {
                AbortJoin("Player initialization failed.");

                yield break;
            }

            loadingOverlay.SetVisible(false); // oculta el overlay de carga, ya que el jugador esta listo para jugar.
        }

        private void AbortJoin(string message)
        {
            SetError(message);

            if (PhotonNetwork.InRoom)
            {
                PhotonNetwork.LeaveRoom(false); // el false es para salir y que se libere el lugar para que entre otro jugador. "BecomeInactive = false"
            }
        }

        private void SetError(string message) // debugger para errores.  
        {
            loadingOverlay?.SetVisible(false);

            Status = message;

            Debug.LogError(message, this);
        }

        public override void OnJoinRoomFailed(short code, string message)
        {
            joining = false;

            SetError(message);
        }

        public override void OnCreateRoomFailed(short code, string message)
        {
            joining = false;

            SetError(message);
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            loadingOverlay?.SetVisible(false);
            // el ? es si no es null llama al metodo, en este caso SetVisible. 
            joining = false;
            localPlayer = null;

            Status = cause.ToString(); // pasa la causa de disconnect a Status para que se vea en el overlay de carga.
        }

        public override void OnLeftRoom()
        {
            loadingOverlay?.SetVisible(false);

            joining = false;
            localPlayer = null;

            Status = "Left room";
        }

        private void OnApplicationQuit()
        {
            quitting = true;
        }

        private void OnDestroy()
        {
            if (!ownsConnection)
            {
                return;
            }

            Application.runInBackground = previousRunInBackground;

            if (!quitting && PhotonNetwork.IsConnected)
            {
                PhotonNetwork.Disconnect(); // desconecta si esta conectado a photon y su estado de quitting esta en true todavia. 
            }
        }
    }
}
