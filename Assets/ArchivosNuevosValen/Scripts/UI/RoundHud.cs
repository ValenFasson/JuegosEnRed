using System.Text;
using Photon.Pun;
using Photon.Realtime;
using Shooter.Flow;
using Shooter.Networking;
using Shooter.Rounds;
using TMPro;
using UnityEngine;

namespace Shooter.UI
{
    public sealed class RoundHud : MonoBehaviour
    {
        private const float RefreshInterval = 0.2f;

        [SerializeField] private RoundManager rounds;
        [SerializeField] private ShooterSession session;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text countdown;

        private readonly StringBuilder text = new StringBuilder();

        private float nextRefresh;

        private void Awake()
        {
            if (rounds == null)
            {
                rounds = FindFirstObjectByType<RoundManager>();
            }

            if (session == null)
            {
                session = FindFirstObjectByType<ShooterSession>();
            }
        }

        private void Start()
        {
            if (status != null)
            {
                status.richText = false;
            }
        }

        private void Update()
        {
            if (status == null || rounds == null || Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshInterval;

            RefreshCountdown();
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (!PhotonNetwork.InRoom || !rounds.HasState)
            {
                status.text = GetConnectionStatus();

                return;
            }

            text.Clear();

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (flow != null && flow.Phase == MatchFlowPhase.Reconnecting)
            {
                text.Append("Esperando reconexión (").Append(Mathf.CeilToInt(flow.SecondsRemaining)).Append("s)\n");
            }

            text.Append("Round ").Append(rounds.RoundNumber).Append(" | ").Append(rounds.Phase);

            if (rounds.Phase == RoundPhase.Countdown && rounds.SecondsRemaining <= 0f)
            {
                text.Append("\nWaiting for players");
            }

            if (!rounds.IsParticipant(PhotonNetwork.LocalPlayer.ActorNumber) && rounds.Phase != RoundPhase.MatchEnded)
            {
                text.Append("\nEsperando próxima ronda");
            }

            int connected = 0;

            foreach (Player player in PhotonNetwork.PlayerList)
            {
                if (!player.IsInactive)
                {
                    connected++;
                }
            }

            text.Append("\nAlive: ").Append(rounds.AliveCount);
            text.Append("\nConnected: ").Append(connected);
            text.Append("\nPing: ").Append(PhotonNetwork.GetPing()).Append(" ms");

            if (flow != null)
            {
                text.Append("\nVoice: ").Append(Shooter.Chat.PlayerProximityVoice.LocalStatus);
            }

            AppendWinner();
            AppendScores();

            status.text = text.ToString();
        }

        private void RefreshCountdown()
        {
            if (countdown == null)
            {
                return;
            }

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            bool visible = PhotonNetwork.InRoom && rounds.HasState && (flow == null || flow.Phase == MatchFlowPhase.InMatch) && (rounds.Phase == RoundPhase.Countdown || rounds.Phase == RoundPhase.RoundEnded);

            countdown.gameObject.SetActive(visible);

            if (visible)
            {
                countdown.text = Mathf.CeilToInt(rounds.SecondsRemaining).ToString();
            }
        }

        private void AppendWinner()
        {
            RoundPhase phase = rounds.Phase;

            if (phase != RoundPhase.RoundEnded && phase != RoundPhase.MatchEnded)
            {
                return;
            }

            string winner = rounds.WinnerActor == 0 ? "Draw" : GetPlayerName(rounds.WinnerActor);

            text.Append("\nWinner: ").Append(winner);
        }

        private void AppendScores()
        {
            foreach (Player player in PhotonNetwork.PlayerList)
            {
                text.Append('\n').Append(GetPlayerName(player.ActorNumber)).Append(": ").Append(rounds.ScoreOf(player.ActorNumber)).Append(" / ").Append(RoundManager.TargetScore);

                if (player.IsInactive)
                {
                    text.Append(" (Disconnected)");
                }
                else if (!rounds.IsParticipant(player.ActorNumber) && rounds.Phase != RoundPhase.MatchEnded)
                {
                    text.Append(" (Waiting)");
                }
            }
        }

        private string GetConnectionStatus()
        {
            if (ShooterSceneFlow.Active != null)
            {
                return ShooterSceneFlow.Active.Status;
            }

            if (session != null)
            {
                return session.Status;
            }

            return "Waiting";
        }

        private static string GetPlayerName(int actor)
        {
            Player player = PhotonNetwork.CurrentRoom?.GetPlayer(actor);

            if (player == null || string.IsNullOrWhiteSpace(player.NickName))
            {
                return $"Player {actor}";
            }

            return player.NickName;
        }
    }
}
