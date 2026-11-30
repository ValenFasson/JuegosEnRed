using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Photon.Pun;
using Shooter.Flow;
using Shooter.Rounds;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Networking;
using UnityEngine.UI;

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
        private readonly List<GameObject> avatarIcons = new List<GameObject>();
        private readonly List<Texture2D> avatarTextures = new List<Texture2D>();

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
                if (!visible) ClearAvatars();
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
            List<int> avatarPositions = new List<int>(entries.Length);

            foreach (MatchPlayerResult item in entries)
            {
                names.Append("      ");
                avatarPositions.Add(names.Length);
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
            ShowAvatars(entries, avatarPositions);
        }

        private static string Localize(
            string key, params object[] arguments)
        {
            return LocalizationSettings.StringDatabase
                .GetLocalizedString("UI", key, arguments);
        }

        private void ShowAvatars(MatchPlayerResult[] entries, List<int> positions)
        {
            ClearAvatars();
            if (players == null || PhotonNetwork.CurrentRoom == null) return;
            players.ForceMeshUpdate();
            RectTransform textRect = players.rectTransform;
            float top = textRect.rect.height * (1f - textRect.pivot.y);
            for (int i = 0; i < entries.Length; i++)
            {
                int charIndex = -1;
                for (int j = 0; j < players.textInfo.characterCount; j++)
                {
                    if (players.textInfo.characterInfo[j].index >= positions[i]) { charIndex = j; break; }
                }
                if (charIndex < 0) continue;
                TMP_CharacterInfo character = players.textInfo.characterInfo[charIndex];
                TMP_LineInfo line = players.textInfo.lineInfo[character.lineNumber];
                float size = Mathf.Clamp((line.ascender - line.descender) * 0.8f, 12f, 28f);
                GameObject obj = new GameObject("Avatar resultado", typeof(RectTransform), typeof(RawImage));
                obj.transform.SetParent(players.transform, false);
                RectTransform rect = obj.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.sizeDelta = new Vector2(size, size);
                float left = -textRect.rect.width * textRect.pivot.x;
                rect.anchoredPosition = new Vector2(character.origin - left - size - 2f, (line.ascender + line.descender) * 0.5f - top);
                RawImage image = obj.GetComponent<RawImage>();
                image.color = new Color(0.35f, 0.35f, 0.35f, 1f);
                image.raycastTarget = false;
                avatarIcons.Add(obj);
                Photon.Realtime.Player player = PhotonNetwork.CurrentRoom.GetPlayer(entries[i].Actor);
                if (AvatarProfile.TryGetSeed(player, out string seed)) StartCoroutine(LoadResultAvatar(image, seed));
            }
        }

        private IEnumerator LoadResultAvatar(RawImage image, string seed)
        {
            using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(AvatarProfile.GetAvatarUrl(seed)))
            {
                request.timeout = 15;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success || image == null) yield break;
                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                avatarTextures.Add(texture);
                image.texture = texture;
                image.color = Color.white;
            }
        }

        private void ClearAvatars()
        {
            StopAllCoroutines();
            foreach (GameObject icon in avatarIcons) if (icon != null) Destroy(icon);
            foreach (Texture2D texture in avatarTextures) if (texture != null) Destroy(texture);
            avatarIcons.Clear();
            avatarTextures.Clear();
        }

        private void OnDestroy() { ClearAvatars(); }
    }
}
