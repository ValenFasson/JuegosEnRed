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
    private readonly Queue<KillcamTrack.Fire> shots = new Queue<KillcamTrack.Fire>();
    private readonly List<KillcamTracer> tracers = new List<KillcamTracer>();
    private readonly RaycastHit[] obstacles = new RaycastHit[24];
    private int lastSequence;
    private float lastFire;
    internal static bool Playing => active != null && active.stage != null;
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

    internal static void RecordShot(int actor, int sequence, GunDefinition gun, Vector3 origin, Vector3 direction)
    {
        if (active != null && active.stage == null && active.tracks.TryGetValue(actor, out var track))
            track.RecordShot(sequence, gun, origin, direction);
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
        // Dar tiempo en pantalla al vuelo final, incluso en disparos a quemarropa.
        float slowStart = Mathf.Max(start, impact - Mathf.Max(.15f, flight));
        const float slowAt = ImpactAt - .55f;
        float time = elapsed < slowAt
            ? Mathf.Lerp(start, slowStart, elapsed / slowAt)
            : elapsed < ImpactAt
                ? Mathf.Lerp(slowStart, impact, (elapsed - slowAt) / (ImpactAt - slowAt))
                : Mathf.Lerp(impact, end, (elapsed - ImpactAt) / (Playback - ImpactAt));

        foreach (var track in tracks.Values)
            if (track != winner) track.Sample(time);
        Pose eye = winner.Sample(time);
        FollowEyes(eye, time - (impact - flight));

        while (shots.Count > 0 && time >= shots.Peek().time)
        {
            var fire = shots.Dequeue();
            if (fire.sequence != lastSequence)
            {
                lastSequence = fire.sequence;
                lastFire = fire.time;
                if (fire.gun != null && fire.gun.Audio.Shot != null)
                    stage.GetComponent<AudioSource>().PlayOneShot(fire.gun.Audio.Shot, .65f);
            }
            Launch(fire);
        }
        foreach (var tracer in tracers) tracer.Sample(time);
        float kick = Mathf.Clamp01(1 - (time - lastFire) / .18f);
        winner.PoseHands(lastSequence, kick);
        if (!hit && elapsed >= ImpactAt)
        {
            hit = true;
            reticle.ConfirmHit(true);
        }
        reticle.Refresh(replay.transform.forward, 6 + kick * 7, true, false);
        progress.anchorMax = new Vector2(elapsed / Playback, 1);
    }

    private void FollowEyes(Pose eye, float sinceShot)
    {
        float aim = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.32f, 0, sinceShot));
        Vector3 direction = shot.Point - shot.Origin;
        Quaternion rotation = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction) : eye.rotation;
        replay.transform.SetPositionAndRotation(Vector3.Lerp(eye.position, shot.Origin, aim),
            Quaternion.Slerp(eye.rotation, rotation, aim));
    }

    private void Launch(KillcamTrack.Fire fire)
    {
        if (fire.gun == null || fire.gun.ProjectilePrefab == null) return;
        Vector3 from = winner.Muzzle(fire.sequence, fire.origin);
        Vector3 to = shot.Point;
        float duration = flight;
        if (!fire.decisive)
        {
            float range = fire.gun.Range;
            int count = Physics.RaycastNonAlloc(fire.origin, fire.direction, obstacles, range,
                Physics.DefaultRaycastLayers & ~PlayerRagdoll.Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (obstacles[i].collider.GetComponentInParent<ShooterPlayer>() != null) continue;
                range = Mathf.Min(range, obstacles[i].distance);
            }
            to = fire.origin + fire.direction * range;
            duration = range / fire.gun.ProjectileSpeed;
        }
        KillcamTracer tracer = null;
        foreach (var available in tracers)
            if (available.Available) { tracer = available; break; }
        if (tracer == null)
        {
            var source = fire.gun.ProjectilePrefab.GetComponentInChildren<MeshRenderer>(true);
            if (source == null) return;
            tracer = new KillcamTracer(actors.transform, source);
            tracers.Add(tracer);
        }
        tracer.Launch(from, to, fire.time, duration);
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
            ? Mathf.Min(impact - start, Mathf.Max(.07f, Vector3.Distance(shot.Origin, shot.Point) / gun.ProjectileSpeed)) : 0;

        lastFire = float.NegativeInfinity;
        lastSequence = -1;
        winner.ScheduleShots(shots, shot, gun, impact - flight, start);
        stage = new GameObject("Final kill replay", typeof(AudioSource));
        replay = stage.AddComponent<Camera>();
        replay.CopyFrom(original);
        replay.fieldOfView = 90;
        replay.nearClipPlane = .03f;
        original.enabled = false;
        foreach (var player in FindObjectsByType<PlayerAnimation>(FindObjectsSortMode.None)) Hide(player);
        foreach (var pickup in FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None)) Hide(pickup);

        actors = new GameObject("Replay actors");
        // Las copias estan en coordenadas de mundo, fuera de la camara.
        actors.transform.SetParent(transform, true);
        foreach (var track in tracks.Values)
            track.CreateCopy(actors.transform, track == winner ? replay.transform : null);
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
        tracers.Clear();
        hit = false;
    }
}
