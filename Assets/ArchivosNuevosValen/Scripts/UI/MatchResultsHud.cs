using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Photon.Pun;
using Shooter.Flow;
using Shooter.Rounds;
using TMPro;
using UnityEngine;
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
        private readonly List<GameObject> avatarIcons = new List<GameObject>();
        private readonly List<Texture2D> avatarTextures = new List<Texture2D>();

        private void Awake()
        {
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
                if (!visible) ClearAvatars();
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
                names.Append("      ").Append(item.Actor).Append("  ").AppendLine(item.Name ?? $"Player {item.Actor}");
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

            ShowAvatars(entries);
        }

        private void ShowAvatars(MatchPlayerResult[] entries)
        {
            ClearAvatars();
            if (players == null || PhotonNetwork.CurrentRoom == null) return;

            // La geometria de TMP permite alinear cada imagen con su linea de texto.
            players.ForceMeshUpdate();
            RectTransform textRect = players.rectTransform;
            float top = textRect.rect.height * (1f - textRect.pivot.y);
            for (int i = 0; i < entries.Length && i + 1 < players.textInfo.lineCount; i++)
            {
                TMP_LineInfo line = players.textInfo.lineInfo[i + 1];
                float size = Mathf.Clamp((line.ascender - line.descender) * 0.8f, 12f, 28f);
                GameObject iconObject = new GameObject("Avatar resultado", typeof(RectTransform), typeof(RawImage));
                iconObject.transform.SetParent(players.transform, false);
                RectTransform iconRect = iconObject.GetComponent<RectTransform>();
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 1f);
                iconRect.pivot = new Vector2(0f, 0.5f);
                iconRect.sizeDelta = new Vector2(size, size);
                iconRect.anchoredPosition = new Vector2(2f, (line.ascender + line.descender) * 0.5f - top);
                RawImage icon = iconObject.GetComponent<RawImage>();
                icon.color = new Color(0.35f, 0.35f, 0.35f, 1f);
                icon.raycastTarget = false;
                avatarIcons.Add(iconObject);

                Photon.Realtime.Player player = PhotonNetwork.CurrentRoom.GetPlayer(entries[i].Actor);
                if (AvatarProfile.TryGetSeed(player, out string seed))
                    StartCoroutine(LoadResultAvatar(icon, seed));
            }
        }

        private IEnumerator LoadResultAvatar(RawImage icon, string seed)
        {
            using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(AvatarProfile.GetAvatarUrl(seed)))
            {
                request.timeout = 15;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success || icon == null) yield break;
                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                avatarTextures.Add(texture);
                icon.texture = texture;
                icon.color = Color.white;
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

        private void OnDestroy()
        {
            ClearAvatars();
        }
    }
}
