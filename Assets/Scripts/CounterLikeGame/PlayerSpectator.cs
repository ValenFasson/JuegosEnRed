using Photon.Pun;
using Shooter.Chat;
using Shooter.Flow;
using Shooter.Players;
using Shooter.Rounds;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using static CombatUi;

namespace Shooter.UI
{
    // Se ejecuta despues del movimiento remoto y antes de la camara de la baja final.
    [DefaultExecutionOrder(150)]
    public sealed class PlayerSpectator : MonoBehaviour
    {
        private readonly RaycastHit[] obstacles = new RaycastHit[24];
        private RoundManager rounds;
        private Camera original, spectator;
        private ShooterPlayer target;
        private PlayerAnimation animationView;
        private PlayerMovement movement;
        private PlayerHealth targetHealth;
        private int actor, round;
        private float retryAt, distance;
        private RectTransform bar;
        private TMP_Text title, nickname, previous, next;
        private CanvasGroup controls;
        private Locale locale;

        internal bool Watching => spectator != null && spectator.enabled;

        internal void Bind(RoundManager manager, Transform canvas)
        {
            rounds = manager;
            BuildBar(canvas);
        }

        private void LateUpdate()
        {
            if (!CanWatch())
            {
                StopWatching();
                return;
            }

            if (round != rounds.RoundNumber)
            {
                StopWatching();
                round = rounds.RoundNumber;
            }

            var keyboard = Keyboard.current;
            int step = 0;
            if (keyboard != null && !RoomTextChat.IsEditing && !ShooterFlowHud.IsLeaveOpen)
            {
                if (keyboard.leftArrowKey.wasPressedThisFrame) step = -1;
                else if (keyboard.rightArrowKey.wasPressedThisFrame) step = 1;
            }

            if (step != 0 || !Available(target) || (targetHealth != null && targetHealth.IsDead))
            {
                if (step == 0 && Time.unscaledTime < retryAt) return;
                SelectTarget(step < 0 ? -1 : 1);
                if (target == null)
                {
                    StopWatching();
                    retryAt = Time.unscaledTime + .25f;
                    return;
                }
            }

            if (!Watching) StartWatching();
            Follow();
            RefreshBar();
        }

        private bool CanWatch()
        {
            if (rounds == null || !PhotonNetwork.InRoom || ShooterPlayer.LocalCamera == null ||
                (rounds.Phase != RoundPhase.Playing && rounds.Phase != RoundPhase.RoundEnded)) return false;
            int local = PhotonNetwork.LocalPlayer.ActorNumber;
            if (!rounds.IsParticipant(local) || rounds.IsAlive(local)) return false;
            var flow = ShooterSceneFlow.Active;
            return flow == null || (flow.Phase == MatchFlowPhase.InMatch && !flow.IsBusy && !flow.CanMoveWhileWaiting);
        }

        private bool Available(ShooterPlayer player)
        {
            if (player == null || !player.isActiveAndEnabled || !player.IsInitialized ||
                player.IsLocal || player.IsLobbyAvatar || player.LookPivot == null) return false;

            int id = player.photonView.OwnerActorNr;
            var owner = PhotonNetwork.CurrentRoom.GetPlayer(id);
            return id != PhotonNetwork.LocalPlayer.ActorNumber && owner != null && !owner.IsInactive &&
                rounds.IsAlive(id);
        }

        // Orden circular por ActorNumber. Solo se busca al cambiar de objetivo.
        private void SelectTarget(int direction)
        {
            ShooterPlayer candidate = null, wrap = null;
            foreach (var player in FindObjectsByType<ShooterPlayer>(FindObjectsSortMode.None))
            {
                if (!Available(player)) continue;
                int id = player.photonView.OwnerActorNr;
                if (RoundCombatContext.IsEliminated(id, RoundCombatContext.MatchIndex, round) ||
                    (player.TryGetComponent<PlayerHealth>(out var health) && health.IsDead)) continue;
                if (wrap == null || direction * (id - wrap.photonView.OwnerActorNr) < 0) wrap = player;
                if (direction * (id - actor) > 0 &&
                    (candidate == null || direction * (id - candidate.photonView.OwnerActorNr) < 0))
                    candidate = player;
            }

            target = candidate != null ? candidate : wrap;
            if (target == null) return;
            actor = target.photonView.OwnerActorNr;
            animationView = target.GetComponent<PlayerAnimation>();
            movement = target.GetComponent<PlayerMovement>();
            targetHealth = target.GetComponent<PlayerHealth>();
            distance = 4;
            retryAt = 0;
        }

        private void StartWatching()
        {
            original = ShooterPlayer.LocalCamera;
            if (spectator == null)
                spectator = new GameObject("Spectator camera", typeof(Camera)).GetComponent<Camera>();
            spectator.CopyFrom(original);
            spectator.fieldOfView = 70;
            spectator.nearClipPlane = .05f;
            spectator.enabled = true;
            original.enabled = false;
        }

        private void Follow()
        {
            float crouch = movement != null ? movement.CrouchAmount : 0;
            float pitch = animationView != null ? animationView.ViewPitch : 0;
            Transform body = target.transform;
            Vector3 focus = body.position + Vector3.up *
                (target.LookPivot.position.y - body.position.y - .48f * crouch);
            Quaternion aim = body.rotation * Quaternion.Euler(Mathf.Clamp(pitch, -50, 60), 0, 0);
            Vector3 offset = aim * new Vector3(.92f, .86f, -3.35f);
            float limit = offset.magnitude;
            Vector3 direction = offset / limit;
            int hits = Physics.SphereCastNonAlloc(focus, .17f, direction, obstacles, limit,
                Physics.DefaultRaycastLayers & ~PlayerRagdoll.Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var collider = obstacles[i].collider;
                if (collider.GetComponentInParent<ShooterPlayer>() != null ||
                    collider.GetComponentInParent<WeaponPickup>() != null) continue;
                limit = Mathf.Min(limit, Mathf.Max(0, obstacles[i].distance - .04f));
            }

            // Acercar al instante ante una pared, recuperar distancia gradualmente.
            distance = Mathf.Min(limit, distance + Time.unscaledDeltaTime * 6);
            Vector3 position = focus + direction * distance;
            spectator.transform.SetPositionAndRotation(position,
                Quaternion.LookRotation(focus + aim * Vector3.forward * 5 - Vector3.up * .65f - position));
        }

        private void StopWatching()
        {
            if (Watching)
            {
                spectator.enabled = false;
                if (original != null) original.enabled = true;
            }
            if (bar != null && bar.gameObject.activeSelf) bar.gameObject.SetActive(false);
            actor = 0;
            target = null;
            retryAt = 0;
        }

        private void OnDisable() => StopWatching();

        private void OnDestroy()
        {
            if (spectator != null) Destroy(spectator.gameObject);
            if (bar != null) Destroy(bar.gameObject);
        }

        private void RefreshBar()
        {
            bool visible = !ShooterFlowHud.IsLeaveOpen && LocalizationSettings.InitializationOperation.IsDone;
            if (bar.gameObject.activeSelf != visible) bar.gameObject.SetActive(visible);
            if (!visible) return;
            if (locale != LocalizationSettings.SelectedLocale)
            {
                locale = LocalizationSettings.SelectedLocale;
                var strings = LocalizationSettings.StringDatabase;
                title.text = strings.GetLocalizedString("UI", "Spectating").ToUpperInvariant();
                previous.text = strings.GetLocalizedString("UI", "SpectatePrevious");
                next.text = strings.GetLocalizedString("UI", "SpectateNext");
            }
            string name = PhotonNetwork.CurrentRoom.GetPlayer(actor)?.NickName;
            if (string.IsNullOrWhiteSpace(name)) name = "#" + actor;
            if (nickname.text != name) nickname.text = name.Replace('\n', ' ').Replace('\r', ' ');
            controls.alpha = rounds.AliveCount > 1 && !RoomTextChat.IsEditing ? 1 : .45f;
        }

        private void BuildBar(Transform canvas)
        {
            bar = Box(canvas, "Spectator", 0, 84, 688, 106, Panel).rectTransform;
            bar.anchorMin = bar.anchorMax = new Vector2(.5f, 0);
            Box(bar, "Accent", 0, 51, 688, 4, Mint);
            title = Label(bar, "Mode", 0, 20, 316, 30, 21, Mint);
            nickname = Label(bar, "Player", 0, -12, 316, 46, 32, Color.white);
            nickname.richText = nickname.parseCtrlCharacters = false;
            nickname.overflowMode = TextOverflowModes.Ellipsis;
            var keys = Rect(bar, "Switch player", 0, 0, 688, 106);
            controls = keys.gameObject.AddComponent<CanvasGroup>();
            controls.blocksRaycasts = false;
            previous = Key(keys, -1);
            next = Key(keys, 1);
            bar.gameObject.SetActive(false);
            bar.SetAsFirstSibling();
        }

        private static TMP_Text Key(Transform parent, int side)
        {
            var key = Box(parent, "Arrow", side * 254, 11, 52, 34, Track).rectTransform;
            Box(key, "Shaft", 0, 0, 23, 3, Amber);
            for (int i = -1; i <= 1; i += 2)
            {
                var tip = Box(key, "Tip", side * 7, i * 4, 13, 3, Amber).rectTransform;
                tip.localRotation = Quaternion.Euler(0, 0, -45 * side * i);
            }
            return Label(parent, "Action", side * 254, -20, 152, 26, 21, Ice);
        }
    }
}
