using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using Shooter.Chat;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Shooter.Flow
{
    // Usa el listado del HUD existente en lugar de dibujar otro panel.
    public sealed class ShooterLobbyAvatars : MonoBehaviourPunCallbacks
    {
        private sealed class Entry
        {
            public string seed;
            public Texture2D texture;
            public RawImage image;
        }
        private readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        private readonly Dictionary<int, int> playerPositions = new Dictionary<int, int>();
        private TMP_Text status;
        private float nextRefresh;

        public void Initialize(TMP_Text label) { status = label; }
        public void ClearPlayerPositions() { playerPositions.Clear(); }
        public void SetPlayerPosition(int actor, int characterIndex) { playerPositions[actor] = characterIndex; }

        private void Start()
        {
            if (PhotonNetwork.InRoom) AvatarProfile.PublishLocalSeed();
        }

        public override void OnJoinedRoom() { AvatarProfile.PublishLocalSeed(); }

        private void Update()
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;
            bool visible = status != null && status.isActiveAndEnabled && PhotonNetwork.InRoom && flow != null && flow.IsLobbyActive;
            if (!visible)
            {
                foreach (Entry entry in entries.Values)
                    if (entry.image != null) entry.image.gameObject.SetActive(false);
                return;
            }
            if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame &&
                !RoomTextChat.IsEditing && !ShooterFlowHud.IsLeaveOpen)
                AvatarProfile.ChangeLocalSeed();
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.25f;
            RefreshAvatars();
        }

        private void RefreshAvatars()
        {
            if (status == null || !PhotonNetwork.InRoom) return;
            status.ForceMeshUpdate();
            var active = new HashSet<int>();
            foreach (Player player in PhotonNetwork.PlayerList)
            {
                if (player.IsInactive) continue;
                int actor = player.ActorNumber;
                active.Add(actor);
                if (!entries.TryGetValue(actor, out Entry entry))
                {
                    GameObject obj = new GameObject("Avatar lobby", typeof(RectTransform), typeof(RawImage));
                    obj.transform.SetParent(status.transform, false);
                    RawImage image = obj.GetComponent<RawImage>();
                    image.raycastTarget = false;
                    image.color = new Color(0.45f, 0.45f, 0.45f, 1f);
                    entry = new Entry { image = image };
                    entries.Add(actor, entry);
                }
                int characterIndex = -1;
                if (playerPositions.TryGetValue(actor, out int textIndex))
                {
                    for (int i = 0; i < status.textInfo.characterCount; i++)
                    {
                        if (status.textInfo.characterInfo[i].index >= textIndex) { characterIndex = i; break; }
                    }
                }
                bool hasLine = characterIndex >= 0;
                entry.image.gameObject.SetActive(hasLine);
                if (hasLine)
                {
                    TMP_CharacterInfo character = status.textInfo.characterInfo[characterIndex];
                    int lineIndex = character.lineNumber;
                    TMP_LineInfo line = status.textInfo.lineInfo[lineIndex];
                    RectTransform textRect = status.rectTransform;
                    RectTransform imageRect = entry.image.rectTransform;
                    float size = Mathf.Clamp((line.ascender - line.descender) * 0.8f, 10f, 28f);
                    imageRect.anchorMin = imageRect.anchorMax = new Vector2(0f, 1f);
                    imageRect.pivot = new Vector2(0f, 0.5f);
                    imageRect.sizeDelta = new Vector2(size, size);
                    float top = textRect.rect.height * (1f - textRect.pivot.y);
                    float left = -textRect.rect.width * textRect.pivot.x;
                    imageRect.anchoredPosition = new Vector2(character.origin - left, (line.ascender + line.descender) * 0.5f - top);
                }
                if (AvatarProfile.TryGetSeed(player, out string seed) && entry.seed != seed)
                {
                    entry.seed = seed;
                    if (entry.texture != null) Destroy(entry.texture);
                    entry.texture = null;
                    entry.image.texture = null;
                    entry.image.color = new Color(0.45f, 0.45f, 0.45f, 1f);
                    StartCoroutine(LoadAvatar(actor, seed));
                }
            }
            var removed = new List<int>();
            foreach (int actor in entries.Keys) if (!active.Contains(actor)) removed.Add(actor);
            foreach (int actor in removed)
            {
                Entry entry = entries[actor];
                if (entry.texture != null) Destroy(entry.texture);
                if (entry.image != null) Destroy(entry.image.gameObject);
                entries.Remove(actor);
            }
        }

        private IEnumerator LoadAvatar(int actor, string seed)
        {
            using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(AvatarProfile.GetAvatarUrl(seed)))
            {
                request.timeout = 15;
                yield return request.SendWebRequest();
                if (!entries.TryGetValue(actor, out Entry entry) || entry.seed != seed) yield break;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("No se pudo descargar el avatar: " + request.error);
                    yield break;
                }
                entry.texture = DownloadHandlerTexture.GetContent(request);
                if (entry.image != null)
                {
                    entry.image.texture = entry.texture;
                    entry.image.color = Color.white;
                }
            }
        }

        private void OnDestroy()
        {
            foreach (Entry entry in entries.Values)
                if (entry.texture != null) Destroy(entry.texture);
        }
    }
}
