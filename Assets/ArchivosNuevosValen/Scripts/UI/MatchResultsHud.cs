
using System.Linq;
using System.Text;
using Photon.Pun;
using Shooter.Flow;
using Shooter.Rounds;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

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
        private bool resultsDirty = true;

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

        private void OnEnable()
        {
            LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;

            resultsDirty = true;
        }

        private void OnDisable()
        {
            LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        }

        private void OnLocaleChanged(Locale locale)
        {
            resultsDirty = true;
        }

        private void Update()
        {
            if (panel == null || rounds == null ||
                Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + 0.2f;

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            bool visible = PhotonNetwork.InRoom &&
                (flow != null
                    ? flow.Phase == MatchFlowPhase.Results
                    : rounds.Phase == RoundPhase.MatchEnded);

            bool changed = panel.activeSelf != visible;

            if (changed)
            {
                panel.SetActive(visible);

                resultsDirty = true;
            }

            if (!visible ||
                !LocalizationSettings.InitializationOperation.IsDone)
            {
                return;
            }

            if (resultsDirty)
            {
                RefreshResults(flow);

                resultsDirty = false;
            }

            if (footer != null)
            {
                if (flow != null)
                {
                    footer.text = Localize(
                        "NextMatchCountdown",
                        Mathf.CeilToInt(flow.SecondsRemaining));
                }
                else
                {
                    footer.text = string.Empty;
                }
            }
        }

        private void RefreshResults(ShooterSceneFlow flow)
        {
            if (title != null)
            {
                if (flow != null && flow.MatchAborted)
                {
                    title.text = Localize("MatchAborted");
                }
                else
                {
                    title.text = Localize("MatchResults");
                }
            }

            StringBuilder names = new StringBuilder()
                .AppendLine(Localize("PlayerID"));

            StringBuilder killCounts = new StringBuilder()
                .AppendLine(Localize("Kills"));

            StringBuilder deathCounts = new StringBuilder()
                .AppendLine(Localize("Deaths"));

            StringBuilder wins = new StringBuilder()
                .AppendLine(Localize("Points"));

            MatchPlayerResult[] entries = rounds.Results
                .OrderByDescending(item => item.Score)
                .ThenByDescending(item => item.Kills)
                .ThenBy(item => item.Actor)
                .ToArray();

            foreach (MatchPlayerResult item in entries)
            {
                string playerName = item.Name;

                if (string.IsNullOrWhiteSpace(playerName))
                {
                    playerName = Localize("PlayerName", item.Actor);
                }

                names.Append(item.Actor)
                    .Append("  ")
                    .AppendLine(playerName);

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

            float fontSize = Mathf.Min(
                32f,
                440f / Mathf.Max(1, entries.Length + 1));

            foreach (TMP_Text column in new[]
            {
                players, kills, deaths, scores
            })
            {
                if (column != null)
                {
                    column.fontSize = fontSize;
                }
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
