using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Shooter.Flow
{
    public sealed class ShooterFlowHud : MonoBehaviour
    {
        private const float RefreshInterval = 0.2f;

        [SerializeField] private TMP_Text status;
        [SerializeField] private Button joinButton;
        [SerializeField] private Button leaveButton;

        private float nextRefresh;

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