using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Shooter.Chat;

namespace Shooter.Flow
{
    // Panel independiente del resto del HUD; solo aparece en el lobby.
    public sealed class ShooterLobbyAvatars : MonoBehaviourPunCallbacks
    {
        private sealed class AvatarEntry
        {
            public string seed;
            public Texture2D image;
            public bool loading;
        }

        private readonly Dictionary<int, AvatarEntry> entries = new Dictionary<int, AvatarEntry>();
        private readonly Dictionary<int, GameObject> rows = new Dictionary<int, GameObject>();
        private GameObject panel;
        private Transform list;
        private Font font;
        private float nextRefresh;

        private void Start()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildPanel();
            if (PhotonNetwork.InRoom) AvatarProfile.PublishLocalSeed();
        }

        public override void OnJoinedRoom()
        {
            AvatarProfile.PublishLocalSeed();
        }

        private void Update()
        {
            if (panel == null) return;
            ShooterSceneFlow flow = ShooterSceneFlow.Active;
            bool visible = PhotonNetwork.InRoom && flow != null && flow.IsLobbyActive;
            if (panel.activeSelf != visible) panel.SetActive(visible);
            if (visible && Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame &&
                !RoomTextChat.IsEditing && !ShooterFlowHud.IsLeaveOpen)
            {
                ChangeAvatar();
            }
            if (!visible || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 1f;
            RefreshPlayers();
        }

        private void BuildPanel()
        {
            GameObject canvasObject = new GameObject("Avatar lobby canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            panel = new GameObject("Player avatars", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasObject.transform, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(1, 0.5f);
            rect.pivot = new Vector2(1, 0.5f);
            rect.anchoredPosition = new Vector2(-20, 0);
            rect.sizeDelta = new Vector2(280, 500);
            panel.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.08f, 0.85f);
            GameObject content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup));
            content.transform.SetParent(panel.transform, false);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.one;
            contentRect.offsetMin = new Vector2(10, 10);
            contentRect.offsetMax = new Vector2(-10, -10);
            VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
            CreateText(content.transform, "AVATARES DEL EQUIPO", 20, 34);
            GameObject buttonObject = new GameObject("Cambiar avatar", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.transform.SetParent(content.transform, false);
            buttonObject.GetComponent<LayoutElement>().preferredHeight = 38;
            buttonObject.GetComponent<Image>().color = new Color(0.17f, 0.33f, 0.25f, 1f);
            buttonObject.GetComponent<Button>().onClick.AddListener(ChangeAvatar);
            Text buttonText = CreateText(buttonObject.transform, "Cambiar avatar [V]", 16, 38);
            Stretch(buttonText.rectTransform);
            GameObject listObject = new GameObject("Players", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            listObject.transform.SetParent(content.transform, false);
            listObject.GetComponent<LayoutElement>().preferredHeight = 350;
            VerticalLayoutGroup listLayout = listObject.GetComponent<VerticalLayoutGroup>();
            listLayout.spacing = 4;
            listLayout.childControlHeight = false;
            listLayout.childForceExpandHeight = false;
            list = listObject.transform;
            panel.SetActive(false);
        }

        private Text CreateText(Transform parent, string value, int size, float height)
        {
            GameObject go = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = height;
            Text text = go.GetComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void ChangeAvatar()
        {
            AvatarProfile.ChangeLocalSeed();
            RefreshPlayers();
        }

        private void RefreshPlayers()
        {
            if (!PhotonNetwork.InRoom || list == null) return;
            var present = new HashSet<int>();
            foreach (Player player in PhotonNetwork.PlayerList)
            {
                if (player.IsInactive) continue;
                int actor = player.ActorNumber;
                present.Add(actor);
                if (!entries.TryGetValue(actor, out AvatarEntry entry))
                {
                    entry = new AvatarEntry();
                    entries.Add(actor, entry);
                }
                if (!rows.TryGetValue(actor, out GameObject row))
                {
                    row = CreateRow();
                    rows.Add(actor, row);
                }
                row.GetComponentInChildren<Text>().text = player.NickName;
                if (AvatarProfile.TryGetSeed(player, out string seed) && entry.seed != seed)
                {
                    entry.seed = seed;
                    if (entry.image != null) Destroy(entry.image);
                    entry.image = null;
                    entry.loading = true;
                    StartCoroutine(DownloadAvatar(actor, seed));
                }
                row.GetComponentInChildren<RawImage>().texture = entry.image;
            }
            var removed = new List<int>();
            foreach (int actor in entries.Keys) if (!present.Contains(actor)) removed.Add(actor);
            foreach (int actor in removed)
            {
                if (entries[actor].image != null) Destroy(entries[actor].image);
                entries.Remove(actor);
                Destroy(rows[actor]);
                rows.Remove(actor);
            }
        }

        private GameObject CreateRow()
        {
            GameObject row = new GameObject("Player", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(list, false);
            row.GetComponent<LayoutElement>().preferredHeight = 64;
            HorizontalLayoutGroup layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = false;
            GameObject image = new GameObject("Avatar", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
            image.transform.SetParent(row.transform, false);
            image.GetComponent<LayoutElement>().preferredWidth = 64;
            image.GetComponent<LayoutElement>().preferredHeight = 64;
            image.GetComponent<RawImage>().raycastTarget = false;
            Text name = CreateText(row.transform, "Jugador", 15, 64);
            name.alignment = TextAnchor.MiddleLeft;
            name.GetComponent<LayoutElement>().flexibleWidth = 1;
            return row;
        }

        private IEnumerator DownloadAvatar(int actor, string seed)
        {
            string url = AvatarProfile.GetAvatarUrl(seed);
            using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(url))
            {
                request.timeout = 15;
                yield return request.SendWebRequest();
                if (!entries.TryGetValue(actor, out AvatarEntry entry) || entry.seed != seed) yield break;
                entry.loading = false;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("No se pudo descargar el avatar: " + request.error);
                    yield break;
                }
                entry.image = DownloadHandlerTexture.GetContent(request);
                if (rows.TryGetValue(actor, out GameObject row) && row != null)
                    row.GetComponentInChildren<RawImage>().texture = entry.image;
            }
        }

        private void OnDestroy()
        {
            foreach (AvatarEntry entry in entries.Values)
                if (entry.image != null) Destroy(entry.image);
        }
    }
}
