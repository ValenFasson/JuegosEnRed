using System.Collections;
using System.Collections.Generic;
using System.Linq;
using static CombatUi;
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
        private const float Width = 1240f;
        private RectTransform board;
        private RectTransform rows;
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
                panel.GetComponent<Image>().color = new Color(.012f, .025f, .045f, .78f);
                board = Box(panel.transform, "Results", 0, 0, Width, 0, Panel).rectTransform;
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

            bool visible = PhotonNetwork.InRoom && rounds.ReplayRemaining <= 0 &&
                (flow != null
                    ? flow.Phase == MatchFlowPhase.Results
                    : rounds.Phase == RoundPhase.MatchEnded);

            bool changed = panel.activeSelf != visible;

            if (changed)
            {
                if (!visible) ClearRows();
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

            Vector2 available = ((RectTransform)panel.transform).rect.size;
            float scale = Mathf.Min(available.x / Width, available.y / board.sizeDelta.y);
            board.localScale = Vector3.one * Mathf.Min(1, scale * .9f);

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
            ClearRows();
            MatchPlayerResult[] entries = rounds.Results
                .OrderByDescending(item => item.Score)
                .ThenByDescending(item => item.Kills)
                .ThenBy(item => item.Actor)
                .ToArray();

            bool aborted = flow != null && flow.MatchAborted;
            float step = Mathf.Min(78, 584f / Mathf.Max(1, entries.Length));
            float height = 246 + entries.Length * step;
            float top = height * .5f;
            board.sizeDelta = new Vector2(Width, height);
            rows = Rect(board, "Rows", 0, 0, Width, height);
            rows.SetAsFirstSibling();
            Box(rows, "Accent", -Width / 2 + 4, top - 54, 8, 64, aborted ? Red : Mint);
            Box(rows, "Header", 0, top - 134, Width - 64, 48, new Color(.1f, .16f, .21f));
            Box(rows, "Separator", 0, -top + 74, Width - 64, 2, Track);

            Header(title, Localize(aborted ? "MatchAborted" : "MatchResults"), 0, top - 54,
                Width - 80, 45, Color.white, TextAlignmentOptions.Left);
            Header(players, Localize("PlayerID"), -244, top - 134, 490, 21, Ice, TextAlignmentOptions.Left);
            Header(kills, Localize("Kills"), 128, top - 134, 170, 21, Ice);
            Header(deaths, Localize("Deaths"), 306, top - 134, 170, 21, Ice);
            Header(scores, Localize("Points"), 490, top - 134, 180, 21, Amber);
            Header(footer, "", 0, -top + 38, Width - 80, 24, Mint);
            Label(rows, "Rank", -548, top - 134, 60, 40, 21, Ice).text = "#";

            for (int i = 0; i < entries.Length; i++)
                AddRow(entries[i], i, top - 164 - (i + .5f) * step, step);
        }

        private void Header(TMP_Text text, string value, float x, float y, float width,
            float fontSize, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            RectTransform rect = text.rectTransform;
            rect.SetParent(board, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width, fontSize * 1.7f);
            rect.anchoredPosition = new Vector2(x, y);
            text.margin = Vector4.zero;
            text.fontSize = text.fontSizeMax = fontSize;
            text.fontSizeMin = fontSize * .65f;
            text.enableAutoSizing = true;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.alignment = alignment;
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.text = value.ToUpperInvariant();
        }

        private void AddRow(MatchPlayerResult item, int index, float y, float step)
        {
            bool local = PhotonNetwork.LocalPlayer?.ActorNumber == item.Actor;
            Color background = local ? new Color(.05f, .27f, .26f) :
                index % 2 == 0 ? new Color(.065f, .105f, .15f) : new Color(.045f, .078f, .115f);
            float height = step - 4;
            float size = Mathf.Min(30, height * .6f);
            var row = Box(rows, "Player " + item.Actor, 0, y, Width - 64, height, background).rectTransform;
            if (local) Box(row, "Local", -585, 0, 6, height, Mint);
            Label(row, "Rank", -548, 0, 66, height, size, index == 0 ? Amber : Ice).text =
                (index + 1).ToString("00");

            string name = string.IsNullOrWhiteSpace(item.Name) ? Localize("PlayerName", item.Actor) : item.Name;
            Label(row, "ID", -411, 0, 54, height, size * .8f, Ice).text = item.Actor.ToString();
            var player = Label(row, "Name", -165, 0, 422, height, size, local ? Mint : Color.white,
                TextAlignmentOptions.Left);
            player.richText = false;
            player.parseCtrlCharacters = false;
            player.fontSizeMin = size * .85f;
            player.overflowMode = TextOverflowModes.Ellipsis;
            player.text = name.Replace('\n', ' ').Replace('\r', ' ');
            Label(row, "Kills", 128, 0, 170, height, size, Color.white).text = item.Kills.ToString();
            Label(row, "Deaths", 306, 0, 170, height, size, Ice).text = item.Deaths.ToString();
            Label(row, "Score", 490, 0, 180, height, size * 1.1f, Amber).text = item.Score.ToString();

            float side = Mathf.Min(46, height * .8f);
            var portrait = Box(row, "Avatar", -468, 0, side, side, Track).rectTransform;
            var initial = Label(portrait, "Initial", 0, 0, side, side, size * .8f, Ice);
            initial.richText = false;
            initial.text = System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant();
            var actor = PhotonNetwork.CurrentRoom?.GetPlayer(item.Actor);
            if (!AvatarProfile.TryGetSeed(actor, out string seed)) return;

            var image = Rect(portrait, "Photo", 0, 0, side, side).gameObject.AddComponent<RawImage>();
            image.enabled = false;
            image.raycastTarget = false;
            StartCoroutine(LoadResultAvatar(image, initial, seed));
        }

        private static string Localize(
            string key, params object[] arguments)
        {
            return LocalizationSettings.StringDatabase
                .GetLocalizedString("UI", key, arguments);
        }

        private IEnumerator LoadResultAvatar(RawImage image, TMP_Text initial, string seed)
        {
            using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(AvatarProfile.GetAvatarUrl(seed)))
            {
                request.timeout = 15;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success || image == null) yield break;
                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                avatarTextures.Add(texture);
                image.texture = texture;
                initial.enabled = false;
                image.enabled = true;
            }
        }

        private void ClearRows()
        {
            StopAllCoroutines();
            if (rows != null)
            {
                rows.gameObject.SetActive(false);
                Destroy(rows.gameObject);
                rows = null;
            }
            foreach (Texture2D texture in avatarTextures) if (texture != null) Destroy(texture);
            avatarTextures.Clear();
        }

        private void OnDestroy() { ClearRows(); }
    }
}
