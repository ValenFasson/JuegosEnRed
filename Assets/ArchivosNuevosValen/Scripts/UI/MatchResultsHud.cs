using System.Linq;
using System.Text;
using Photon.Pun;
using Shooter.Flow;
using Shooter.Rounds;
using TMPro;
using UnityEngine;

namespace Shooter.UI
{
    [DisallowMultipleComponent]
    public sealed class MatchResultsHud : MonoBehaviour
    {
        [SerializeField] private RoundManager rounds;
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text players;
        [SerializeField] private TMP_Text kills;
        [SerializeField] private TMP_Text deaths;
        [SerializeField] private TMP_Text scores;
        [SerializeField] private TMP_Text footer;

        private float nextRefresh;

        private void Awake()
        {
            if (rounds == null)
            {
                rounds = FindFirstObjectByType<RoundManager>();
            }

            if (panel != null)
            {
                panel.SetActive(false);
            }

            if (players != null)
            {
                players.richText = false;
            }
        }

        private void Update()
        {
            if (panel == null || rounds == null || Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + 0.2f;

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            bool visible = PhotonNetwork.InRoom && (flow != null ? flow.Phase == MatchFlowPhase.Results : rounds.Phase == RoundPhase.MatchEnded);

            bool changed = panel.activeSelf != visible;

            if (changed)
            {
                panel.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            if (changed)
            {
                RefreshResults(flow);
            }

            if (footer != null)
            {
                footer.text = flow != null ? $"Siguiente partida en {Mathf.CeilToInt(flow.SecondsRemaining)}s" : string.Empty;
            }
        }

        private void RefreshResults(ShooterSceneFlow flow)
        {
            if (title != null)
            {
                title.text = flow != null && flow.MatchAborted ? "Partida interrumpida" : "Resultados de la partida";
            }

            StringBuilder names = new StringBuilder("ID / Jugador\n");
            StringBuilder killCounts = new StringBuilder("Kills\n");
            StringBuilder deathCounts = new StringBuilder("Muertes\n");
            StringBuilder wins = new StringBuilder("Puntos\n");

            MatchPlayerResult[] entries = rounds.Results.OrderByDescending(item => item.Score).ThenByDescending(item => item.Kills).ThenBy(item => item.Actor).ToArray();

            foreach (MatchPlayerResult item in entries)
            {
                names.Append(item.Actor).Append("  ").AppendLine(item.Name ?? $"Player {item.Actor}");
                killCounts.AppendLine(item.Kills.ToString());
                deathCounts.AppendLine(item.Deaths.ToString());
                wins.AppendLine(item.Score.ToString());
            }

            if (players != null)
            {
                players.text = names.ToString();
            }

            if (kills != null)
            {
                kills.text = killCounts.ToString();
            }

            if (deaths != null)
            {
                deaths.text = deathCounts.ToString();
            }

            if (scores != null)
            {
                scores.text = wins.ToString();
            }


            float fontSize = Mathf.Min(32f, 440f / Mathf.Max(1, entries.Length + 1));

            foreach (TMP_Text column in new[] { players, kills, deaths, scores })
            {
                if (column != null)
                {
                    column.fontSize = fontSize;
                }
            }
        }
    }
}
