using Photon.Pun;
using Shooter.Chat;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;

namespace Shooter.Flow
{
    [DefaultExecutionOrder(-100)]
    public sealed class ShooterFlowHud : MonoBehaviour
    {
        private const float RefreshInterval = 0.2f;

        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text countdown;
        [SerializeField] private Button joinButton;
        [SerializeField] private Button leaveButton;
        [FormerlySerializedAs("toggleLeaveWithSpace")]
        [SerializeField] private bool toggleLeaveWithEscape;

        [Header("Main Menu")]
        [SerializeField] private GameObject namePanel;
        [SerializeField] private TMP_InputField nameInput;
        [SerializeField] private TMP_InputField roomInput;
        [SerializeField] private Button confirmNameButton;
        [SerializeField] private Button cancelNameButton;
        [SerializeField] private Button reconnectButton;

        [Header("Pause")]
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private GameObject leavePanel;
        [SerializeField] private GameObject areYouSurePanel;
        [SerializeField] private Button requestLeaveButton;
        [SerializeField] private Button cancelLeaveButton;

        public static bool IsLeaveOpen { get; private set; }

        private float nextRefresh;
        private ShooterLobbyAvatars lobbyAvatars;

        private bool HasPauseConfiguration => pausePanel != null && leavePanel != null && areYouSurePanel != null && requestLeaveButton != null && leaveButton != null && cancelLeaveButton != null;

        private void Awake()
        {
            BindMainMenuLocalizedText();
            if (leavePanel != null)
            {
                Shooter.UI.ShooterMusicVolumeControl volumeControl =
                    gameObject.AddComponent<Shooter.UI.ShooterMusicVolumeControl>();
                volumeControl.Initialize(leavePanel.transform);
            }
            if (status != null)
            {
                lobbyAvatars = gameObject.AddComponent<ShooterLobbyAvatars>();
                lobbyAvatars.Initialize(status);
            }
            if (namePanel != null)
            {
                namePanel.SetActive(false);

                if (nameInput != null)
                {
                    nameInput.characterLimit = 24;
                }

                if (roomInput != null)
                {
                    roomInput.characterLimit = 32;
                }
            }

            if (reconnectButton != null)
            {
                BindLocalizedText(
                    reconnectButton.GetComponentInChildren<TMP_Text>(true),
                    "Reconnect");
            }

            if (reconnectButton != null)
            {
                reconnectButton.gameObject.SetActive(false);
            }

            if (!toggleLeaveWithEscape)
            {
                return;
            }

            if (!HasPauseConfiguration)
            {
                Debug.LogError("Invalid pause menu configuration.", this);

                toggleLeaveWithEscape = false;

                return;
            }

            SetPauseOpen(false, false);
        }

        private static void BindMainMenuLocalizedText()
        {
            BindLocalizedText(
                GameObject.Find("ConnectionStatusText")?.GetComponent<TMP_Text>(),
                "ConnectionStatus");

            BindLocalizedText(
                GameObject.Find("CloseButton")?.GetComponentInChildren<TMP_Text>(true),
                "Exit");

            Transform orderer = GameObject.Find("InfoContainer")?.transform.Find("Orderer");

            if (orderer == null)
            {
                return;
            }

            string[] titleKeys =
            {
                "InfoChallengeTitle",
                "InfoStyleTitle",
                "InfoVoiceTitle"
            };

            string[] descriptionKeys =
            {
                "InfoChallengeDescription",
                "InfoStyleDescription",
                "InfoVoiceDescription"
            };

            int count = Mathf.Min(orderer.childCount, titleKeys.Length);

            for (int i = 0; i < count; i++)
            {
                Transform card = orderer.GetChild(i);

                BindLocalizedText(
                    card.Find("InfoHeadline")?.GetComponent<TMP_Text>(),
                    titleKeys[i]);

                BindLocalizedText(
                    card.Find("InfoText")?.GetComponent<TMP_Text>(),
                    descriptionKeys[i]);
            }
        }

        private static void BindLocalizedText(TMP_Text target, string key)
        {
            if (target == null)
            {
                return;
            }

            LocalizeStringEvent localizedText = target.GetComponent<LocalizeStringEvent>();

            if (localizedText == null)
            {
                localizedText = target.gameObject.AddComponent<LocalizeStringEvent>();
            }

            localizedText.OnUpdateString.AddListener(value => target.text = value);
            localizedText.StringReference = new LocalizedString("UI", key);
        }

        private void OnEnable()
        {
            if (nameInput != null)
            {
                nameInput.onSubmit.AddListener(SubmitName);
            }

            if (roomInput != null)
            {
                roomInput.onSubmit.AddListener(SubmitName);
            }

            if (confirmNameButton != null)
            {
                confirmNameButton.onClick.AddListener(ConfirmName);
            }

            if (cancelNameButton != null)
            {
                cancelNameButton.onClick.AddListener(CancelName);
            }

            if (reconnectButton != null)
            {
                reconnectButton.onClick.AddListener(Reconnect);
            }

            if (joinButton != null)
            {
                joinButton.onClick.AddListener(Join);
            }

            if (leaveButton != null)
            {
                leaveButton.onClick.AddListener(Leave);
            }

            if (toggleLeaveWithEscape)
            {
                requestLeaveButton.onClick.AddListener(RequestLeave);
                cancelLeaveButton.onClick.AddListener(CancelLeave);
            }
        }

        private void OnDisable()
        {
            if (confirmNameButton != null)
            {
                confirmNameButton.onClick.RemoveListener(ConfirmName);
            }

            if (cancelNameButton != null)
            {
                cancelNameButton.onClick.RemoveListener(CancelName);
            }

            if (reconnectButton != null)
            {
                reconnectButton.onClick.RemoveListener(Reconnect);
            }

            if (joinButton != null)
            {
                joinButton.onClick.RemoveListener(Join);
            }

            if (leaveButton != null)
            {
                leaveButton.onClick.RemoveListener(Leave);
            }

            if (nameInput != null)
            {
                nameInput.onSubmit.RemoveListener(SubmitName);
            }

            if (roomInput != null)
            {
                roomInput.onSubmit.RemoveListener(SubmitName);
            }

            if (toggleLeaveWithEscape)
            {
                IsLeaveOpen = false;

                if (requestLeaveButton != null)
                {
                    requestLeaveButton.onClick.RemoveListener(RequestLeave);
                }

                if (cancelLeaveButton != null)
                {
                    cancelLeaveButton.onClick.RemoveListener(CancelLeave);
                }

                if (pausePanel != null)
                {
                    pausePanel.SetActive(false);
                }
            }
        }

        private void Update()
        {
            UpdateLeaveMenu();

            if (namePanel != null && namePanel.activeSelf && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                CancelName();
            }

            if (Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshInterval;

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (flow == null)
            {
                return;
            }

            RefreshButtons(flow);
            RefreshCountdown(flow);
            RefreshStatus(flow);
        }

        private void UpdateLeaveMenu()
        {
            if (!toggleLeaveWithEscape)
            {
                return;
            }

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (!CanOpenPause(flow))
            {
                if (IsLeaveOpen)
                {
                    SetPauseOpen(false, false);
                }

                return;
            }

            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame || RoomTextChat.IsEditing)
            {
                return;
            }

            SetPauseOpen(!IsLeaveOpen, true);
        }

        private static bool CanOpenPause(ShooterSceneFlow flow)
        {
            return flow != null && flow.CanRequestLeave && !SceneLoadingOverlay.IsVisible;
        }

        private void SetPauseOpen(bool open, bool updateCursor)
        {
            IsLeaveOpen = open;

            SetConfirmation(false);

            if (pausePanel != null)
            {
                pausePanel.SetActive(open);
            }

            if (updateCursor)
            {
                Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = open;
            }
        }

        private void SetConfirmation(bool confirming)
        {
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            if (leavePanel != null)
            {
                leavePanel.SetActive(!confirming);
            }

            if (areYouSurePanel != null)
            {
                areYouSurePanel.SetActive(confirming);
            }
        }

        private void RequestLeave()
        {
            if (IsLeaveOpen && CanOpenPause(ShooterSceneFlow.Active))
            {
                SetConfirmation(true);
            }
        }

        private void CancelLeave()
        {
            if (IsLeaveOpen)
            {
                SetConfirmation(false);
            }
        }

        public void Join()
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (flow == null || flow.IsBusy || namePanel == null || nameInput == null)
            {
                return;
            }

            namePanel.SetActive(true);

            nameInput.text = flow.Nickname ?? string.Empty;

            if (roomInput != null)
            {
                roomInput.text = flow.DefaultRoomName;
            }

            nameInput.Select();
            nameInput.ActivateInputField();
        }

        private void SubmitName(string value)
        {
            ConfirmName();
        }

        private void ConfirmName()
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (flow == null || flow.IsBusy || nameInput == null || namePanel == null || !namePanel.activeSelf || string.IsNullOrWhiteSpace(nameInput.text))
            {
                return;
            }

            flow.BeginSkinSelection(nameInput.text, roomInput != null ? roomInput.text : null);

            if (flow.IsBusy)
            {
                CancelName();
            }
        }

        private void CancelName()
        {
            if (nameInput != null)
            {
                nameInput.DeactivateInputField();
            }

            if (roomInput != null)
            {
                roomInput.DeactivateInputField();
            }

            if (namePanel != null)
            {
                namePanel.SetActive(false);
            }

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void Reconnect()
        {
            ShooterSceneFlow.Active?.ReconnectToMatch();
        }

        public void Leave()
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (flow == null || flow.IsBusy)
            {
                return;
            }

            if (toggleLeaveWithEscape && (!IsLeaveOpen || areYouSurePanel == null || !areYouSurePanel.activeInHierarchy))
            {
                return;
            }

            if (!PhotonNetwork.InRoom)
            {
                return;
            }

            flow.LeaveToMenu();

            if (toggleLeaveWithEscape && flow.IsBusy)
            {
                SetPauseOpen(false, false);
            }
        }

        public void QuitGame()
        {
            Application.Quit();

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        private void RefreshButtons(ShooterSceneFlow flow)
        {
            bool inRoom = PhotonNetwork.InRoom;

            bool choosingName = namePanel != null && namePanel.activeSelf;

            if (reconnectButton != null)
            {
                reconnectButton.gameObject.SetActive(flow.CanReconnect && !choosingName);
            }

            if (confirmNameButton != null)
            {
                confirmNameButton.interactable = !flow.IsBusy && nameInput != null && !string.IsNullOrWhiteSpace(nameInput.text);
            }

            if (joinButton != null)
            {
                joinButton.interactable = !inRoom && !flow.IsBusy && !choosingName;
            }

            if (leaveButton != null)
            {
                leaveButton.interactable = inRoom && !flow.IsBusy;
            }
        }

        private void RefreshCountdown(ShooterSceneFlow flow)
        {
            if (countdown == null)
            {
                return;
            }

            bool visible = PhotonNetwork.InRoom && flow.Phase == MatchFlowPhase.LobbyCountdown;

            countdown.gameObject.SetActive(visible);

            if (visible)
            {
                countdown.text = Mathf.CeilToInt(flow.SecondsRemaining).ToString();
            }
        }

        private static string Localize(string key, params object[] arguments)
        {
            return LocalizationSettings.StringDatabase.GetLocalizedString(
                "UI",
                key,
                arguments);
        }



        private static string GetLocalizedFlowStatus(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }

            switch (message)
            {
                case "Ready":
                    return Localize("Ready");

                case "Connecting":
                    return Localize("Connecting");

                case "Reconectando...":
                    return Localize("Reconnecting");

                case "Connection lost":
                    return Localize("ConnectionLost");

                case "A network session is already active.":
                    return Localize("SessionAlreadyActive");

                case "Configure the Photon AppId.":
                    return Localize("PhotonAppIdMissing");

                case "Ingresá un nombre de hasta 24 caracteres.":
                    return Localize("InvalidNickname");

                case "Ingresá una sala de hasta 32 caracteres.":
                    return Localize("InvalidRoomName");

                case "Connection request failed.":
                    return Localize("ConnectionFailed");

                case "Room request failed.":
                    return Localize("RoomRequestFailed");

                case "La sala está llena.":
                    return Localize("RoomFull");

                case "Leaving room":
                    return Localize("LeavingRoom");

                case "No se pudo solicitar la reconexión.":
                    return Localize("ReconnectionRequestFailed");

                case "La partida anterior ya no está disponible.":
                    return Localize("PreviousMatchUnavailable");

                case "No se pudo preparar la reconexión.":
                    return Localize("ReconnectionPreparationFailed");

                case "Player properties initialization failed.":
                    return Localize("PlayerInitializationFailed");

                case "Match interrupted.":
                    return Localize("MatchInterruptedStatus");

                case "Invalid room configuration.":
                    return Localize("InvalidRoomConfiguration");

                case "Invalid menu or lobby scene.":
                    return Localize("InvalidMenuOrLobby");

                case "Invalid map list.":
                    return Localize("InvalidMapList");

                case "Invalid map selector.":
                    return Localize("InvalidMapSelector");

                case "Incompatible room configuration.":
                    return Localize("IncompatibleRoom");
            }

            if (message.StartsWith("Joining "))
            {
                return Localize(
                    "JoiningRoom",
                    message.Substring("Joining ".Length));
            }

            if (message.StartsWith("In room "))
            {
                return Localize(
                    "InRoom",
                    message.Substring("In room ".Length));
            }

            if (message.StartsWith("Disconnected: "))
            {
                return Localize(
                    "Disconnected",
                    message.Substring("Disconnected: ".Length));
            }

            if (message.StartsWith("Join failed "))
            {
                return Localize(
                    "JoinFailed",
                    message.Substring("Join failed ".Length));
            }

            if (message.StartsWith("Create failed "))
            {
                return Localize(
                    "CreateFailed",
                    message.Substring("Create failed ".Length));
            }

            if (message.StartsWith("Invalid map: "))
            {
                return Localize(
                    "InvalidMap",
                    message.Substring("Invalid map: ".Length));
            }

            if (message.StartsWith("Invalid map "))
            {
                return Localize(
                    "InvalidMap",
                    message.Substring("Invalid map ".Length));
            }

            if (message.StartsWith("Map ") &&
                message.EndsWith(" initialization timed out."))
            {
                string map = message.Substring(
                    "Map ".Length,
                    message.Length -
                    "Map ".Length -
                    " initialization timed out.".Length);

                return Localize("MapInitializationTimeout", map);
            }

            if (message.StartsWith("Scene ") &&
                message.EndsWith(" was not loaded in time."))
            {
                string scene = message.Substring(
                    "Scene ".Length,
                    message.Length -
                    "Scene ".Length -
                    " was not loaded in time.".Length);

                return Localize("SceneLoadTimeout", scene);
            }

            if (message.StartsWith("Player initialization timed out in ") &&
                message.EndsWith("."))
            {
                string scene = message.Substring(
                    "Player initialization timed out in ".Length,
                    message.Length -
                    "Player initialization timed out in ".Length - 1);

                return Localize("PlayerInitializationTimeout", scene);
            }

            return message;
        }



        private void RefreshStatus(ShooterSceneFlow flow)
        {
            if (status == null || !LocalizationSettings.InitializationOperation.IsDone)
            {
                return;
            }

            status.richText = false;

            if (!PhotonNetwork.InRoom)
            {
                status.text = GetLocalizedFlowStatus(flow.Status);

                return;
            }

            int count = PhotonNetwork.PlayerList.Length;
            int seconds = Mathf.CeilToInt(flow.SecondsRemaining);

            status.text = flow.Phase switch
            {
                MatchFlowPhase.Lobby =>
                    Localize("WaitingForPlayers", count, flow.MaxPlayers),

                MatchFlowPhase.LobbyCountdown =>
                    Localize("PlayerCount", count, flow.MaxPlayers),

                MatchFlowPhase.LobbyCleanup =>
                    Localize("PreparingMatch"),

                MatchFlowPhase.LoadingMap =>
                    Localize("LoadingMap", flow.TargetScene, seconds),

                MatchFlowPhase.InMatch =>
                    Localize("CurrentMatch", flow.MatchIndex + 1, flow.TargetScene),

                MatchFlowPhase.Reconnecting =>
                    Localize("WaitingReconnection", seconds),

                MatchFlowPhase.Results =>
                    GetResultsStatus(flow, seconds),

                MatchFlowPhase.Cleanup =>
                    Localize("PreparingNextMap"),

                _ => Localize("ReturningToMenu")
            };

            if (flow.IsLobbyActive)
            {
                status.text += "\n" + Localize("PingValue", PhotonNetwork.GetPing());
                status.text += "\n" + Localize("VoiceValue", PlayerProximityVoice.LocalStatus);
                lobbyAvatars?.ClearPlayerPositions();
                foreach (Photon.Realtime.Player player in PhotonNetwork.PlayerList)
                {
                    if (!player.IsInactive)
                    {
                        lobbyAvatars?.SetPlayerPosition(player.ActorNumber, status.text.Length + 1);
                        status.text += "\n      " + player.NickName;
                    }
                }
                status.text += "\n" + Localize("ChangeAvatar");
            }
        }


        private static string GetResultsStatus(ShooterSceneFlow flow, int seconds)
        {
            if (flow.MatchAborted)
            {
                return Localize("MatchInterrupted", seconds);
            }

            return Localize("MatchResultsCountdown", seconds);
        }
    }
}
