using System.Text;
using Photon.Pun;
using Photon.Realtime;
using Shooter.Networking;
using Shooter.Rounds;
using TMPro;
using UnityEngine;

namespace Shooter.UI
{
    public sealed class RoundHud : MonoBehaviour
    {
        [SerializeField] private RoundManager rounds;
        [SerializeField] private ShooterSession session;
        [SerializeField] private TMP_Text status;
        private float nextRefresh;

        private void Start()
        { if (status != null) status.richText = false; }

        private void Update()
        {
            if (status == null || rounds == null || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.2f;
            if (!PhotonNetwork.InRoom || !rounds.HasState)
            { status.text = session != null ? session.Status : "Waiting"; return; }
            var text = new StringBuilder();
            text.Append("Round ").Append(rounds.RoundNumber).Append(" | ").Append(rounds.Phase);
            if (rounds.Phase == RoundPhase.Countdown || rounds.Phase == RoundPhase.RoundEnded)
                text.Append(" | ").Append(Mathf.CeilToInt(rounds.SecondsRemaining)).Append('s');
            if (rounds.Phase == RoundPhase.Countdown && rounds.SecondsRemaining <= 0f)
                text.Append(rounds.UsesCombatHealth ? "\nWaiting for spawn / combat reset" : "\nWaiting for spawn");
            text.Append("\nAlive: ").Append(rounds.AliveCount);
            if (rounds.Phase == RoundPhase.RoundEnded || rounds.Phase == RoundPhase.MatchEnded)
                text.Append("\nWinner: ").Append(rounds.WinnerActor == 0 ? "Draw" : NameOf(rounds.WinnerActor));
            foreach (Player player in PhotonNetwork.PlayerList)
                text.Append('\n').Append(NameOf(player.ActorNumber)).Append(": ")
                    .Append(rounds.ScoreOf(player.ActorNumber)).Append(" / 5");
            status.text = text.ToString();
        }

        private static string NameOf(int actor)
        {
            Player player = PhotonNetwork.CurrentRoom.GetPlayer(actor);
            return player != null && !string.IsNullOrWhiteSpace(player.NickName) ?
                player.NickName : $"Player {actor}";
        }
    }
}
