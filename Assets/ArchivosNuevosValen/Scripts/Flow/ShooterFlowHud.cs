using Photon.Pun;
using Shooter.Chat;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;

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

        private void RefreshStatus(ShooterSceneFlow flow)
        {
            if (status == null)
            {
                return;
            }

            status.richText = false;

            if (!PhotonNetwork.InRoom)
            {
                status.text = flow.Status;

                return;
            }

            int count = PhotonNetwork.PlayerList.Length;
            int seconds = Mathf.CeilToInt(flow.SecondsRemaining);

            status.text = flow.Phase switch
            {
                MatchFlowPhase.Lobby => $"Waiting for players ({count}/{flow.MaxPlayers}) - Minimum 2",
                MatchFlowPhase.LobbyCountdown => $"Players ({count}/{flow.MaxPlayers})",
                MatchFlowPhase.LobbyCleanup => "Preparing match...",
                MatchFlowPhase.LoadingMap => $"Loading {flow.TargetScene} ({seconds}s)",
                MatchFlowPhase.InMatch => $"Match {flow.MatchIndex + 1} | {flow.TargetScene}",
                MatchFlowPhase.Reconnecting => $"Esperando reconexión ({seconds}s)",
                MatchFlowPhase.Results => GetResultsStatus(flow, seconds),
                MatchFlowPhase.Cleanup => "Preparing next map...",
                _ => "Returning to menu"
            };

            if (flow.IsLobbyActive)
            {
                status.text += $"\nPing: {PhotonNetwork.GetPing()} ms\nVoice: {PlayerProximityVoice.LocalStatus}";
                lobbyAvatars?.ClearPlayerPositions();
                foreach (Photon.Realtime.Player player in PhotonNetwork.PlayerList)
                {
                    if (!player.IsInactive)
                    {
                        lobbyAvatars?.SetPlayerPosition(player.ActorNumber, status.text.Length + 1);
                        status.text += "\n      " + player.NickName;
                    }
                }
                status.text += "\n[V] Cambiar avatar";
            }
        }

        private static string GetResultsStatus(ShooterSceneFlow flow, int seconds)
        {
            if (flow.MatchAborted)
            {
                return $"Match interrupted: not enough players | Next in {seconds}s";
            }

            return $"Match results | Next in {seconds}s";
        }
    }
}
