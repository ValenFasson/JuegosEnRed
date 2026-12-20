using System.Collections;
using Hashtable = ExitGames.Client.Photon.Hashtable; // hay otro Hashtable en System.Collections
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Components;

/// <summary>
/// Pantalla de seleccion de skin, antes de la partida.
///
/// - En el flujo Shooter, permite elegir una skin antes de conectar y entrar al lobby.
/// - Sin ShooterSceneFlow activo, conserva el modo de prueba independiente con Photon.
/// - Las flechas cambian la skin; PlayerSkin conserva la seleccion para el prefab de jugador.
/// </summary>
public class SkinSelectManager : MonoBehaviourPunCallbacks
{
    private const string ReadyKey = "ready";

    [Header("Photon (tienen que ser iguales a los de CounterLikeTestBootstrap)")]
    [SerializeField] private string roomName = "CounterLike-Duel";
    [SerializeField] private string gameVersion = "CounterLike-Test-1";

    [Header("Partida")]
    [Tooltip("Cuantos jugadores tienen que estar listos para empezar. En 1 se puede probar solo.")]
    [SerializeField, Range(1, 8)] private int partySize = 2;
    [SerializeField] private string gameSceneName = "PlayerTestScene";
    [Tooltip("Segundos entre que estan todos listos y que empieza. Sirve para poder arrepentirse.")]
    [SerializeField] private float startDelay = 2f;

    [Header("Skins")]
    [Tooltip("El prefab del jugador: de ahi sale la lista de skins.")]
    [SerializeField] private PlayerSkin playerPrefab;
    [SerializeField] private SkinDisplay myDisplay;
    [Tooltip("Lugares para los otros jugadores de la sala.")]
    [SerializeField] private SkinDisplay[] otherDisplays;

    [Header("UI")]
    [SerializeField] private TMP_Text skinNameText;
    [SerializeField] private TMP_Text readyText;
    [SerializeField] private TMP_Text playersReadyText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button readyButton;
    [SerializeField] private Button cancelButton;
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color selectedColor = new Color(1f, 0.72f, 0.4f);

    private int skinIndex;
    private bool isReady;
    private Coroutine startRoutine;
    private Shooter.Flow.ShooterSceneFlow SceneFlow => Shooter.Flow.ShooterSceneFlow.Active;
    private bool IsShooterFlow => SceneFlow != null;

    private void Start()
    {
        // La partida esconde el mouse: aca lo necesitamos.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        previousButton.onClick.AddListener(PreviousSkin);
        nextButton.onClick.AddListener(NextSkin);
        readyButton.onClick.AddListener(Ready);
        cancelButton.onClick.AddListener(CancelReady);

        BindLocalizedText(cancelButton.GetComponentInChildren<TMP_Text>(true), "Cancel");

        ShowSkin();
        UpdateButtons();

        if (IsShooterFlow)
        {
            RefreshLocalizedText();
            for (int i = 0; i < otherDisplays.Length; i++)
                otherDisplays[i].Show(null);
            return;
        }

        UpdatePlayers();
        Connect();
    }

    private void Update()
    {
        if (IsShooterFlow)
            statusText.text = Localize("ChooseSkinToContinue");
    }

    private void OnEnable() { LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged; }
    private void OnDisable() { LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged; }
    private void OnLocaleChanged(Locale locale) { RefreshLocalizedText(); }

    private void RefreshLocalizedText()
    {
        if (IsShooterFlow)
        {
            if (statusText != null) statusText.text = Localize("ChooseSkinToContinue");
            if (playersReadyText != null) playersReadyText.text = Localize("ChooseSkinToContinue");
        }
        else
        {
            UpdateButtons();
            if (PhotonNetwork.InRoom) UpdatePlayers();
        }
    }

    private static string Localize(string key, params object[] arguments)
    {
        return LocalizationSettings.StringDatabase.GetLocalizedString("UI", key, arguments);
    }

    private static void BindLocalizedText(TMP_Text target, string key)
    {
        if (target == null) return;
        LocalizeStringEvent localized = target.GetComponent<LocalizeStringEvent>();
        if (localized == null) localized = target.gameObject.AddComponent<LocalizeStringEvent>();
        localized.OnUpdateString.AddListener(value => target.text = value);
        localized.StringReference = new LocalizedString("UI", key);
    }

    // =====================================================================
    // Elegir la skin
    // =====================================================================

    private void PreviousSkin()
    {
        ChangeSkin(-1);
    }

    private void NextSkin()
    {
        ChangeSkin(1);
    }

    private void ChangeSkin(int step)
    {
        if (isReady)
            return;

        // Al pasar el final vuelve al principio (y al reves).
        int count = playerPrefab.SkinCount;
        skinIndex = (skinIndex + step + count) % count;
        ShowSkin();
    }

    private void ShowSkin()
    {
        skinNameText.text = playerPrefab.GetSkinName(skinIndex);
        myDisplay.Show(playerPrefab.GetSkin(skinIndex));

        // Queda guardada para la partida y los demas la ven.
        PlayerSkin.Choose(skinIndex);
    }

    // =====================================================================
    // Listo / Cancelar
    // =====================================================================

    private void Ready()
    {
        if (IsShooterFlow)
        {
            PlayerSkin.Choose(skinIndex);
            isReady = true;
            UpdateButtons();

            if (!SceneFlow.ContinueFromSkinSelection())
            {
                isReady = false;
                UpdateButtons();
                statusText.text = SceneFlow.Status;
            }

            return;
        }

        SetReady(true);
    }

    private void CancelReady()
    {
        if (IsShooterFlow)
        {
            SceneFlow.CancelSkinSelection();
            return;
        }

        SetReady(false);
    }

    private void SetReady(bool ready)
    {
        if (!PhotonNetwork.InRoom)
            return;

        isReady = ready;

        Hashtable properties = new Hashtable();
        properties.Add(ReadyKey, ready);
        PhotonNetwork.LocalPlayer.SetCustomProperties(properties);

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        previousButton.interactable = !isReady;
        nextButton.interactable = !isReady;
        readyButton.interactable = !isReady && (IsShooterFlow || PhotonNetwork.InRoom);
        cancelButton.gameObject.SetActive(IsShooterFlow || isReady);

        if (readyText != null)
            readyText.text = Localize(IsShooterFlow ? "Continue" : "Ready");

        skinNameText.color = isReady ? selectedColor : normalColor;
        skinNameText.fontStyle = isReady ? FontStyles.Underline : FontStyles.Normal;
        readyText.fontStyle = isReady ? FontStyles.Underline : FontStyles.Normal;
    }

    // =====================================================================
    // Los demas jugadores
    // =====================================================================

    /// <summary>Actualiza el contador de listos y los personajes de los otros.</summary>
    private void UpdatePlayers()
    {
        int readyCount = CountReady();
        playersReadyText.text = Localize("PlayersReadyCount", readyCount, partySize);

        int place = 0;
        if (PhotonNetwork.InRoom)
        {
            Player[] others = PhotonNetwork.PlayerListOthers;
            for (int i = 0; i < others.Length && place < otherDisplays.Length; i++)
            {
                otherDisplays[place].Show(GetSkinOf(others[i]));
                place++;
            }
        }

        // Los lugares que sobran quedan vacios.
        for (int i = place; i < otherDisplays.Length; i++)
            otherDisplays[i].Show(null);

        CheckStart(readyCount);
    }

    private GameObject GetSkinOf(Player player)
    {
        if (!player.CustomProperties.ContainsKey(PlayerSkin.SkinKey))
            return null;

        return playerPrefab.GetSkin((int)player.CustomProperties[PlayerSkin.SkinKey]);
    }

    private int CountReady()
    {
        if (!PhotonNetwork.InRoom)
            return 0;

        int count = 0;
        Player[] players = PhotonNetwork.PlayerList;
        for (int i = 0; i < players.Length; i++)
        {
            if (IsReady(players[i]))
                count++;
        }

        return count;
    }

    private bool IsReady(Player player)
    {
        return player.CustomProperties.ContainsKey(ReadyKey) && (bool)player.CustomProperties[ReadyKey];
    }

    // =====================================================================
    // Empezar la partida
    // =====================================================================

    private void CheckStart(int readyCount)
    {
        bool everyoneReady = PhotonNetwork.InRoom && readyCount >= partySize;

        if (everyoneReady)
            statusText.text = Localize("MatchStarting");
        else if (PhotonNetwork.InRoom)
            statusText.text = "";

        // Solo el Master Client arranca la partida.
        if (everyoneReady && startRoutine == null && PhotonNetwork.IsMasterClient)
            startRoutine = StartCoroutine(StartGame());

        // Si alguien cancelo o se fue, no se arranca.
        if (!everyoneReady && startRoutine != null)
        {
            StopCoroutine(startRoutine);
            startRoutine = null;
        }
    }

    private IEnumerator StartGame()
    {
        yield return new WaitForSeconds(startDelay);

        // Que no entre nadie mas una vez empezada.
        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.LoadLevel(gameSceneName);
    }

    // =====================================================================
    // Photon
    // =====================================================================

    private void Connect()
    {
        // Cuando el Master Client cargue la partida, los demas la cargan solos.
        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.GameVersion = gameVersion;

        if (PhotonNetwork.IsConnectedAndReady)
        {
            JoinRoom();
            return;
        }

        statusText.text = Localize("Connecting");
        PhotonNetwork.NickName = "Counter-" + Random.Range(1000, 9999);
        PhotonNetwork.ConnectUsingSettings();
    }

    private void JoinRoom()
    {
        RoomOptions options = new RoomOptions();
        options.MaxPlayers = (byte)partySize;
        options.IsVisible = false;
        options.CleanupCacheOnLeave = true;

        statusText.text = Localize("JoiningRoom", roomName);
        PhotonNetwork.JoinOrCreateRoom(roomName, options, TypedLobby.Default);
    }

    public override void OnConnectedToMaster()
    {
        if (IsShooterFlow)
            return;

        JoinRoom();
    }

    public override void OnJoinedRoom()
    {
        if (IsShooterFlow)
            return;

        // Las propiedades quedan de la partida anterior: arrancamos sin estar listos.
        SetReady(false);
        PlayerSkin.Choose(skinIndex);
        UpdatePlayers();
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        if (IsShooterFlow)
            return;

        UpdatePlayers();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        if (IsShooterFlow)
            return;

        UpdatePlayers();
    }

    public override void OnPlayerPropertiesUpdate(Player targetPlayer, Hashtable changedProperties)
    {
        if (IsShooterFlow)
            return;

        UpdatePlayers();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (IsShooterFlow)
            return;

        UpdatePlayers();
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        if (IsShooterFlow)
            return;

        statusText.text = Localize("JoinFailed", message);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        if (IsShooterFlow)
            return;

        isReady = false;
        UpdateButtons();
        UpdatePlayers();
        statusText.text = Localize("Disconnected", cause.ToString());
    }
}
