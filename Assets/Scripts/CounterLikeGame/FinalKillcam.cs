using System.Collections.Generic;
using Photon.Pun;
using Shooter.Players;
using Shooter.Rounds;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using static CombatUi;

[DefaultExecutionOrder(500)]
public sealed class FinalKillcam : MonoBehaviour
{
    internal const int DurationMs = 4200;
    private const float Playback = 3.5f;
    private const float ImpactAt = 2.35f;
    private static FinalKillcam active;

    internal struct Shot
    {
        public int Victim, Sequence;
        public Vector3 Origin, Point;
        public string Weapon;
    }

    internal static bool TryReadShot(int winner, int round, out Shot shot)
    {
        shot = default;
        if (!PhotonNetwork.InRoom || winner <= 0 ||
            !PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoundCombatContext.LastKillKey, out var raw) ||
            raw is not object[] data || data.Length != 8 ||
            data[0] is not int match || match != RoundCombatContext.MatchIndex ||
            data[1] is not int number || number != round || data[2] is not int victim || victim == winner ||
            data[3] is not int killer || killer != winner ||
            data[4] is not Vector3 origin || data[5] is not Vector3 point ||
            data[6] is not string weapon || string.IsNullOrEmpty(weapon) || data[7] is not int sequence) return false;
        shot = new Shot { Victim = victim, Origin = origin, Point = point, Weapon = weapon, Sequence = sequence };
        return true;
    }

    private readonly Dictionary<int, KillcamTrack> tracks = new Dictionary<int, KillcamTrack>();
    private readonly List<Renderer> hidden = new List<Renderer>();
    private RoundManager rounds;
    private int recordedRound = -1;
    private Shot shot;
    private KillcamTrack winner;
    private Camera original, replay;
    private GameObject stage, actors;
    private readonly Queue<float> shots = new Queue<float>();
    private float lastFire;
    internal static bool Playing => active != null && active.stage != null;
    private Transform weapon;
    private GunDefinition gun;
    private CombatReticle reticle;
    private RectTransform progress;
    private float start, impact, end, flight;
    private bool hit;

    private void OnEnable()
    {
        rounds = GetComponent<RoundManager>();
        active = this;
    }

    private void OnDisable()
    {
        if (active == this) active = null;
        StopReplay();
        tracks.Clear();
    }

    internal static void Record(PlayerAnimation player, Transform pivot, float pitch, bool dead)
    {
        if (active == null || active.stage != null || pivot == null || !PhotonNetwork.InRoom) return;
        var manager = active.rounds;
        if (!manager.MatchPoint && manager.ReplayRemaining <= 0) return;
        if (active.recordedRound != manager.RoundNumber)
        {
            active.tracks.Clear();
            active.recordedRound = manager.RoundNumber;
        }
        int actor = player.photonView.OwnerActorNr;
        if (actor <= 0 || !manager.IsParticipant(actor)) return;
        if (!active.tracks.TryGetValue(actor, out var track) || track.Skin != player.Skin)
            active.tracks[actor] = track = new KillcamTrack(player);
        track.Capture(player, pivot, pitch, dead);
    }

    internal static void RecordShot(int actor, int sequence)
    {
        if (active != null && active.stage == null && active.tracks.TryGetValue(actor, out var track))
            track.RecordShot(sequence);
    }

    private void LateUpdate()
    {
        float remaining = rounds.ReplayRemaining;
        if (remaining <= 0 || !PhotonNetwork.InRoom)
        {
            if (stage != null) StopReplay();
            if (!rounds.MatchPoint && tracks.Count > 0) tracks.Clear();
            return;
        }
        // Se deja caer el ragdoll antes de cerrar el historial.
        if (remaining > Playback) return;
        if (stage == null && !Begin()) return;
        float elapsed = Playback - remaining;
        float time = elapsed < ImpactAt
            ? Mathf.Lerp(start, impact, elapsed / ImpactAt)
            : Mathf.Lerp(impact, end, (elapsed - ImpactAt) / (Playback - ImpactAt));

        foreach (var track in tracks.Values)
            if (track != winner) track.Sample(time);
        Pose eye = winner.Sample(time);
        float sinceShot = time - (impact - flight);
        // Corrige el desfase de la interpolacion de red con el disparo validado.
        float aim = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.32f, 0, sinceShot));
        Vector3 direction = shot.Point - shot.Origin;
        Quaternion aimRotation = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction) : eye.rotation;
        replay.transform.SetPositionAndRotation(Vector3.Lerp(eye.position, shot.Origin, aim),
            Quaternion.Slerp(eye.rotation, aimRotation, aim));

        if (shots.Count > 0 && time >= shots.Peek())
        {
            while (shots.Count > 0 && time >= shots.Peek()) lastFire = shots.Dequeue();
            if (gun != null && gun.Audio.Shot != null)
                stage.GetComponent<AudioSource>().PlayOneShot(gun.Audio.Shot, .65f);
        }
        float kick = Mathf.Clamp01(1 - (time - lastFire) / .18f);
        if (weapon != null)
        {
            Pose socket = winner.Socket;
            weapon.localPosition = winner.PlayerScale * (socket.position + socket.rotation * gun.FirstPersonPosition)
                - Vector3.forward * (.05f * kick);
            weapon.localRotation = Quaternion.Euler(-7 * kick, 0, 0) * socket.rotation;
        }
        if (!hit && elapsed >= ImpactAt)
        {
            hit = true;
            reticle.ConfirmHit(true);
        }
        reticle.Refresh(replay.transform.forward, 6 + kick * 7, true, false);
        progress.anchorMax = new Vector2(elapsed / Playback, 1);
    }

    private bool Begin()
    {
        original = ShooterPlayer.LocalCamera;
        if (original == null || !original.enabled || !TryReadShot(rounds.WinnerActor, rounds.RoundNumber, out shot) ||
            shot.Victim != rounds.ReplayVictim || !tracks.TryGetValue(rounds.WinnerActor, out winner) ||
            !tracks.TryGetValue(shot.Victim, out var target) || target.DeathTime < 0) return false;

        impact = target.DeathTime;
        start = Mathf.Clamp(Mathf.Max(winner.Start, target.Start), impact - ImpactAt, impact);
        end = Mathf.Min(target.End, impact + .68f);
        gun = GunDefinition.FindByName(shot.Weapon);
        flight = gun != null && gun.UseProjectile
            ? Mathf.Min(impact - start, Vector3.Distance(shot.Origin, shot.Point) / gun.ProjectileSpeed) : 0;

        lastFire = float.NegativeInfinity;
        winner.ScheduleShots(shots, shot.Sequence, impact - flight, start);
        stage = new GameObject("Final kill replay", typeof(AudioSource));
        replay = stage.AddComponent<Camera>();
        replay.CopyFrom(original);
        replay.fieldOfView = 90;
        original.enabled = false;
        foreach (var player in FindObjectsByType<PlayerAnimation>(FindObjectsSortMode.None)) Hide(player);
        foreach (var pickup in FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None)) Hide(pickup);

        actors = new GameObject("Replay actors");
        // Las copias estan en coordenadas de mundo, fuera de la camara.
        actors.transform.SetParent(transform, true);
        foreach (var track in tracks.Values)
            if (track != winner) track.CreateCopy(actors.transform);
        weapon = KillcamTrack.CreateWeapon(gun, stage.transform);
        if (weapon != null) weapon.localScale *= winner.PlayerScale;
        BuildOverlay();
        return true;
    }

    private void Hide(Component owner)
    {
        foreach (var renderer in owner.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.forceRenderingOff) continue;
            renderer.forceRenderingOff = true;
            hidden.Add(renderer);
        }
    }

    private void BuildOverlay()
    {
        var hud = new GameObject("Replay HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        hud.transform.SetParent(stage.transform, false);
        var canvas = hud.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1;
        var scaler = hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;

        var aim = Rect(hud.transform, "Sight", 0, 0, 160, 160);
        reticle = aim.gameObject.AddComponent<CombatReticle>();
        reticle.raycastTarget = false;
        var upper = Box(hud.transform, "Top", 0, -45, 0, 90, Panel).rectTransform;
        upper.anchorMin = Vector2.up;
        upper.anchorMax = Vector2.one;
        var lower = Box(hud.transform, "Bottom", 0, 48, 0, 96, Panel).rectTransform;
        lower.anchorMin = Vector2.zero;
        lower.anchorMax = Vector2.right;
        string title = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "FinalKill");
        Label(upper, "Title", 0, 0, 800, 60, 36, Amber).text = title.ToUpperInvariant();
        var killer = Label(lower, "Winner", -290, 0, 480, 56, 32, Mint, TextAlignmentOptions.Right);
        var victim = Label(lower, "Victim", 290, 0, 480, 56, 32, Ice, TextAlignmentOptions.Left);
        killer.richText = victim.richText = false;
        killer.parseCtrlCharacters = victim.parseCtrlCharacters = false;
        killer.overflowMode = victim.overflowMode = TextOverflowModes.Ellipsis;
        foreach (var entry in rounds.Results)
        {
            string name = string.IsNullOrWhiteSpace(entry.Name) ? "#" + entry.Actor : entry.Name.Trim();
            if (entry.Actor == rounds.WinnerActor) killer.text = name;
            if (entry.Actor == shot.Victim) victim.text = name;
        }
        Label(lower, "Arrow", 0, 0, 80, 56, 34, Amber).text = ">";
        progress = Box(lower, "Time", 0, -3, 0, 6, Mint).rectTransform;
        progress.anchorMin = progress.anchorMax = Vector2.up;
    }

    private void StopReplay()
    {
        if (original != null && stage != null) original.enabled = true;
        foreach (Renderer renderer in hidden)
            if (renderer != null) renderer.forceRenderingOff = false;
        hidden.Clear();
        if (actors != null) Destroy(actors);
        if (stage != null)
        {
            stage.SetActive(false);
            Destroy(stage);
        }
        stage = null;
        shots.Clear();
        hit = false;
    }
}
