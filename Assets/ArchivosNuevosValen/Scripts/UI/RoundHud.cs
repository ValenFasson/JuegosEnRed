
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using Shooter.Flow;
using Shooter.Networking;
using Shooter.Rounds;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace Shooter.UI
{
    public sealed class RoundHud : MonoBehaviour
    {
        private const float RefreshInterval = 0.2f;

        [SerializeField] private RoundManager rounds;
        [SerializeField] private ShooterSession session;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text countdown;
        [SerializeField] private GameObject deathOverlay;
        [SerializeField] private TMP_Text deathTitle;
        [SerializeField] private TMP_Text deathCause;
        [SerializeField] private TMP_Text deathStatus;

        private readonly StringBuilder text = new StringBuilder();

        private float nextRefresh;
        private PlayerSpectator spectator;
        private float showDeathUntil;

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
            if (rounds != null && deathOverlay != null && rounds.UsesCombatHealth)
            {
                spectator = gameObject.AddComponent<PlayerSpectator>();
                spectator.Bind(rounds, deathOverlay.transform.parent);
            }

            if (status != null)
            {
                status.richText = false;
            }
        }

        private void Update()
        {
            if (status == null || rounds == null ||
                Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshInterval;

            status.enabled = rounds.ReplayRemaining <= 0;
            RefreshCountdown();
            RefreshDeathOverlay();

            if (LocalizationSettings.InitializationOperation.IsDone)
            {
                RefreshStatus();
            }
        }

        private void RefreshDeathOverlay()
        {
            if (deathOverlay == null) return;

            ShooterSceneFlow flow = ShooterSceneFlow.Active;
            int actor = PhotonNetwork.InRoom ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            bool visible = actor > 0 && rounds.HasState &&
                (rounds.Phase == RoundPhase.Playing || rounds.Phase == RoundPhase.RoundEnded) &&
                (flow == null || (flow.Phase == MatchFlowPhase.InMatch && !flow.IsBusy)) &&
                !ShooterFlowHud.IsLeaveOpen && rounds.IsParticipant(actor) && !rounds.IsAlive(actor) &&
                LocalizationSettings.InitializationOperation.IsDone;

            if (!visible) showDeathUntil = 0;
            else if (showDeathUntil == 0) showDeathUntil = Time.unscaledTime + 1.4f;
            if (spectator != null && spectator.Watching && rounds.Phase == RoundPhase.Playing &&
                Time.unscaledTime >= showDeathUntil) visible = false;

            deathOverlay.SetActive(visible);
            if (!visible) return;

            deathTitle.text = Localize("DeathTitle");
            deathCause.text = RoundCombatContext.TryGetKiller(actor, RoundCombatContext.MatchIndex,
                rounds.RoundNumber, out int killer) && killer != actor
                ? Localize("DeathCause", GetPlayerName(killer))
                : Localize("RoundStatus", rounds.RoundNumber, GetLocalizedRoundPhase(rounds.Phase));

            string result = rounds.Phase == RoundPhase.Playing
                ? Localize("AlivePlayers", rounds.AliveCount)
                : rounds.WinnerActor == 0 ? Localize("Draw") : Localize("Winner", GetPlayerName(rounds.WinnerActor));
            deathStatus.text = result + "  |  " + Localize("WaitingNextRound");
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
                text.AppendLine(Localize(
                    "WaitingReconnection",
                    Mathf.CeilToInt(flow.SecondsRemaining)));
            }

            text.Append(Localize(
                "RoundStatus",
                rounds.RoundNumber,
                GetLocalizedRoundPhase(rounds.Phase)));

            if (rounds.Phase == RoundPhase.Countdown &&
                rounds.SecondsRemaining <= 0f)
            {
                text.Append('\n').Append(Localize("WaitingPlayers"));
            }

            if (!rounds.IsParticipant(PhotonNetwork.LocalPlayer.ActorNumber) &&
                rounds.Phase != RoundPhase.MatchEnded)
            {
                text.Append('\n').Append(Localize("WaitingNextRound"));
            }

            int connected = 0;

            foreach (Player player in PhotonNetwork.PlayerList)
            {
                if (!player.IsInactive)
                {
                    connected++;
                }
            }

            text.Append('\n').Append(Localize(
                "AlivePlayers", rounds.AliveCount));

            text.Append('\n').Append(Localize(
                "ConnectedPlayers", connected));

            text.Append('\n').Append(Localize(
                "PingValue", PhotonNetwork.GetPing()));

            if (flow != null)
            {
                text.Append('\n').Append(Localize(
                    "VoiceValue",
                    Shooter.Chat.PlayerProximityVoice.LocalStatus));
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

            bool visible =
                PhotonNetwork.InRoom &&
                rounds.HasState &&
                (flow == null || flow.Phase == MatchFlowPhase.InMatch) &&
                (rounds.Phase == RoundPhase.Countdown ||
                 rounds.Phase == RoundPhase.RoundEnded);

            countdown.gameObject.SetActive(visible);

            if (visible)
            {
                countdown.text =
                    Mathf.CeilToInt(rounds.SecondsRemaining).ToString();
            }
        }

        private void AppendWinner()
        {
            RoundPhase phase = rounds.Phase;

            if (phase != RoundPhase.RoundEnded &&
                phase != RoundPhase.MatchEnded)
            {
                return;
            }

            string winner;

            if (rounds.WinnerActor == 0)
            {
                winner = Localize("Draw");
            }
            else
            {
                winner = GetPlayerName(rounds.WinnerActor);
            }

            text.Append('\n').Append(Localize("Winner", winner));
        }

        private void AppendScores()
        {
            foreach (Player player in PhotonNetwork.PlayerList)
            {
                text.Append('\n').Append(Localize(
                    "PlayerScore",
                    GetPlayerName(player.ActorNumber),
                    rounds.ScoreOf(player.ActorNumber),
                    RoundManager.TargetScore));

                if (player.IsInactive)
                {
                    text.Append(" (")
                        .Append(Localize("PlayerDisconnected"))
                        .Append(')');
                }
                else if (!rounds.IsParticipant(player.ActorNumber) &&
                         rounds.Phase != RoundPhase.MatchEnded)
                {
                    text.Append(" (")
                        .Append(Localize("PlayerWaiting"))
                        .Append(')');
                }
            }
        }

        private string GetConnectionStatus()
        {
            if (ShooterSceneFlow.Active != null)
            {
                return LocalizeConnectionStatus(
                    ShooterSceneFlow.Active.Status);
            }

            if (session != null)
            {
                return LocalizeConnectionStatus(session.Status);
            }

            return Localize("RoundWaiting");
        }

        private static string GetPlayerName(int actor)
        {
            Player player = PhotonNetwork.CurrentRoom?.GetPlayer(actor);

            if (player == null || string.IsNullOrWhiteSpace(player.NickName))
            {
                return Localize("PlayerName", actor);
            }

            return player.NickName;
        }

        private static string GetLocalizedRoundPhase(RoundPhase phase)
        {
            switch (phase)
            {
                case RoundPhase.Waiting:
                    return Localize("RoundWaiting");

                case RoundPhase.Countdown:
                    return Localize("RoundCountdown");

                case RoundPhase.Playing:
                    return Localize("RoundPlaying");

                case RoundPhase.RoundEnded:
                    return Localize("RoundEnded");

                case RoundPhase.MatchEnded:
                    return Localize("MatchEnded");

                default:
                    return phase.ToString();
            }
        }

        private static string LocalizeConnectionStatus(string message)
        {
            switch (message)
            {
                case "Ready":
                    return Localize("Ready");

                case "Waiting":
                    return Localize("RoundWaiting");

                case "Connecting":
                    return Localize("Connecting");

                case "Reconectando...":
                    return Localize("Reconnecting");

                case "Connection lost":
                    return Localize("ConnectionLost");

                default:
                    return message;
            }
        }

        private static string Localize(
            string key, params object[] arguments)
        {
            return LocalizationSettings.StringDatabase
                .GetLocalizedString("UI", key, arguments);
        }
    }
}
