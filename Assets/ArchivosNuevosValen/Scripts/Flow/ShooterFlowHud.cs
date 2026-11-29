using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

namespace Shooter.Flow
{
    public sealed class ShooterFlowHud : MonoBehaviour
    {
        private const float RefreshInterval = 0.2f;

        [SerializeField] private TMP_Text status;
        [SerializeField] private Button joinButton;
        [SerializeField] private Button leaveButton;
        [SerializeField] private bool toggleLeaveWithSpace;

        public static bool IsLeaveOpen { get; private set; }

        private float nextRefresh;

        private void Awake()
        {
            if (toggleLeaveWithSpace && leaveButton != null)
            {
                leaveButton.gameObject.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (joinButton != null)
            {
                joinButton.onClick.AddListener(Join);
            }

            if (leaveButton != null)
            {
                leaveButton.onClick.AddListener(Leave);
            }
        }

        private void OnDisable()
        {
            if (toggleLeaveWithSpace)
            {
                IsLeaveOpen = false;
            }

            if (joinButton != null)
            {
                joinButton.onClick.RemoveListener(Join);
            }

            if (leaveButton != null)
            {
                leaveButton.onClick.RemoveListener(Leave);
            }
        }

        private void Update()
        {
            UpdateLeaveMenu();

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
            RefreshStatus(flow);
        }

        private void UpdateLeaveMenu()
        {
            if (!toggleLeaveWithSpace || leaveButton == null)
            {
                return;
            }

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (flow == null || !flow.IsLobbyActive || SceneLoadingOverlay.IsVisible)
            {
                if (IsLeaveOpen)
                {
                    IsLeaveOpen = false;

                    leaveButton.gameObject.SetActive(false);
                }

                return;
            }

            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

            if (selected != null && selected.GetComponentInParent<TMP_InputField>() != null)
            {
                return;
            }

            if (Keyboard.current == null || !Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                return;
            }

            IsLeaveOpen = !IsLeaveOpen;

            leaveButton.gameObject.SetActive(IsLeaveOpen);

            if (!IsLeaveOpen && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            Cursor.lockState = IsLeaveOpen ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = IsLeaveOpen;
        }

        public void Join()
        {
            ShooterSceneFlow.Active?.ConnectAndJoin();
        }

        public void Leave()
        {
            ShooterSceneFlow.Active?.LeaveToMenu();
        }

        private void RefreshButtons(ShooterSceneFlow flow)
        {
            bool inRoom = PhotonNetwork.InRoom;

            if (joinButton != null)
            {
                joinButton.interactable = !inRoom && !flow.IsBusy;
            }

            if (leaveButton != null)
            {
                leaveButton.interactable = inRoom && !flow.IsBusy;
            }
        }

        private void RefreshStatus(ShooterSceneFlow flow)
        {
            if (status == null)
            {
                return;
            }

            if (!PhotonNetwork.InRoom)
            {
                status.text = flow.Status;

                return;
            }

            int count = PhotonNetwork.CurrentRoom.PlayerCount;
            int seconds = Mathf.CeilToInt(flow.SecondsRemaining);

            status.text = flow.Phase switch
            {
                MatchFlowPhase.Lobby => $"Waiting for players ({count}/{flow.MaxPlayers}) - Minimum 2",
                MatchFlowPhase.LobbyCountdown => $"Match starts in {seconds}s ({count}/{flow.MaxPlayers})",
                MatchFlowPhase.LobbyCleanup => "Preparing match...",
                MatchFlowPhase.LoadingMap => $"Loading {flow.TargetScene} ({seconds}s)",
                MatchFlowPhase.InMatch => $"Match {flow.MatchIndex + 1} | {flow.TargetScene}",
                MatchFlowPhase.Results => GetResultsStatus(flow, seconds),
                MatchFlowPhase.Cleanup => "Preparing next map...",
                _ => "Returning to menu"
            };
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