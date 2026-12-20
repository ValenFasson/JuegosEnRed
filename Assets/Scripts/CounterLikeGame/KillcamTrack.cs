using System.Collections.Generic;
using UnityEngine;

// Historial circular local. No se clonan PhotonViews, hitboxes ni scripts de juego.
internal sealed class KillcamTrack
{
    private const int Capacity = 100;
    private const float Interval = 1f / 24;
    private struct Frame
    {
        public float time;
        public Pose root, eye, gun;
        public GunDefinition definition;
        public Vector3 gunScale;
    }

    private readonly Queue<(int sequence, float time)> shots = new Queue<(int, float)>();
    private int lastSequence = -1;
    public Pose Socket { get; }
    public float PlayerScale { get; }
    private readonly Frame[] frames = new Frame[Capacity];
    private readonly Pose[] poses;
    private readonly Transform[] bones;
    private readonly HumanBodyBones[] ids;
    private readonly GameObject prefab;
    private readonly Vector3 scale;
    private int count, next;
    private Transform model, held;
    private Transform[] copies;
    private GunDefinition shown;
    public GameObject Skin { get; }
    public float DeathTime { get; private set; } = -1;
    public float Start => frames[(next + Capacity - count) % Capacity].time;
    public float End => frames[(next + Capacity - 1) % Capacity].time;

    public KillcamTrack(PlayerAnimation player)
    {
        var socket = player.GetComponent<PlayerWeaponController>().WeaponSocket;
        Socket = socket != null ? new Pose(socket.localPosition, socket.localRotation) : Pose.identity;
        PlayerScale = player.transform.lossyScale.x;
        Skin = player.Skin;
        prefab = player.SkinPrefab;
        scale = Skin.transform.lossyScale;
        var animator = Skin.GetComponent<Animator>();
        // Orden de padres a hijos, incluso en skins con huesos intermedios.
        var map = new Dictionary<Transform, HumanBodyBones>();
        for (int i = 0; i <= (int)HumanBodyBones.RightToes; i++)
        {
            var bone = animator.GetBoneTransform((HumanBodyBones)i);
            if (bone != null) map[bone] = (HumanBodyBones)i;
        }
        var chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        if (chest != null) map[chest] = HumanBodyBones.UpperChest;
        bones = new Transform[map.Count];
        ids = new HumanBodyBones[map.Count];
        int index = 0;
        foreach (Transform t in Skin.GetComponentsInChildren<Transform>(true))
        {
            if (!map.TryGetValue(t, out var id)) continue;
            bones[index] = t;
            ids[index++] = id;
        }
        poses = new Pose[Capacity * bones.Length];
    }

    public void Capture(PlayerAnimation player, Transform pivot, float pitch, bool dead)
    {
        float now = Time.unscaledTime;
        if (count > 0 && now - End < Interval && !(dead && DeathTime < 0)) return;
        if (dead && DeathTime < 0) DeathTime = now;
        Transform hand = player.HeldGun;
        frames[next] = new Frame
        {
            time = now,
            root = Read(Skin.transform),
            eye = new Pose(pivot.position, player.transform.rotation * Quaternion.Euler(pitch, 0, 0)),
            definition = player.HeldDefinition,
            gun = hand != null ? Read(hand) : Pose.identity,
            gunScale = hand != null ? hand.lossyScale : Vector3.one
        };
        for (int i = 0; i < bones.Length; i++)
            poses[next * bones.Length + i] = Read(bones[i]);
        next = (next + 1) % Capacity;
        count = Mathf.Min(count + 1, Capacity);
    }

    public void RecordShot(int sequence)
    {
        if (lastSequence == sequence) return; // un RPC por perdigon
        lastSequence = sequence;
        while (shots.Count > 0 && shots.Peek().time < Start) shots.Dequeue();
        shots.Enqueue((sequence, Time.unscaledTime));
    }

    // Los tiempos relativos evitan reproducir dos veces el disparo decisivo.
    public void ScheduleShots(Queue<float> playback, int sequence, float finalTime, float start)
    {
        foreach (var last in shots)
        {
            if (last.sequence != sequence) continue;
            foreach (var earlier in shots)
            {
                if (earlier.sequence == sequence) break;
                float at = finalTime - (last.time - earlier.time);
                if (at >= start) playback.Enqueue(at);
            }
            break;
        }
        playback.Enqueue(finalTime);
    }

    public void CreateCopy(Transform parent)
    {
        model = Object.Instantiate(prefab, parent).transform;
        model.localScale = scale;
        var animator = model.GetComponent<Animator>();
        copies = new Transform[ids.Length];
        for (int i = 0; i < ids.Length; i++) copies[i] = animator.GetBoneTransform(ids[i]);
        animator.enabled = false;
        foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            renderer.updateWhenOffscreen = true;
    }

    public Pose Sample(float time)
    {
        int a = (next + Capacity - count) % Capacity;
        int b = a;
        for (int i = 1; i < count; i++)
        {
            b = (a + 1) % Capacity;
            if (frames[b].time >= time) break;
            a = b;
        }
        Frame first = frames[a], last = frames[b];
        float t = Mathf.InverseLerp(first.time, last.time, time);
        if (model != null)
        {
            Apply(model, first.root, last.root, t);
            for (int i = 0; i < copies.Length; i++)
                Apply(copies[i], poses[a * bones.Length + i], poses[b * bones.Length + i], t);

            if (shown != first.definition)
            {
                if (held != null) Object.Destroy(held.gameObject);
                shown = first.definition;
                held = CreateWeapon(shown, model.parent);
                if (held != null) held.localScale = first.gunScale;
            }
            if (held != null)
                Apply(held, first.gun, last.gun, first.definition == last.definition ? t : 0);
        }
        return new Pose(Vector3.Lerp(first.eye.position, last.eye.position, t),
            Quaternion.Slerp(first.eye.rotation, last.eye.rotation, t));
    }

    internal static Transform CreateWeapon(GunDefinition gun, Transform parent)
    {
        if (gun == null || gun.Prefab == null) return null;
        var copy = Object.Instantiate(gun.Prefab, parent);
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
        foreach (Animation animation in copy.GetComponentsInChildren<Animation>(true)) animation.enabled = false;
        return copy.transform;
    }

    private static Pose Read(Transform t) => new Pose(t.position, t.rotation);

    private static void Apply(Transform target, Pose a, Pose b, float t)
    {
        target.SetPositionAndRotation(Vector3.Lerp(a.position, b.position, t),
            Quaternion.Slerp(a.rotation, b.rotation, t));
    }
}
