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
        public Pose root, eye, gun, left;
        public bool dual;
        public GunDefinition definition;
        public Vector3 gunScale;
    }

    internal struct Fire
    {
        public float time;
        public int sequence;
        public GunDefinition gun;
        public Vector3 origin, direction;
        public bool decisive;
    }

    private readonly Queue<Fire> shots = new Queue<Fire>();
    private readonly Frame[] frames = new Frame[Capacity];
    private readonly Pose[] poses;
    private readonly Transform[] bones;
    private readonly HumanBodyBones[] ids;
    private readonly GameObject prefab;
    private readonly Vector3 scale;
    private int count, next;
    private Transform model, held, leftHeld, muzzle, leftMuzzle, view;
    private FirstPersonBody body;
    private readonly FirstPersonBody bodySettings;
    private readonly Pose rightSocket, leftSocket;
    private readonly float playerScale;
    private Transform[] copies;
    private GunDefinition shown;
    public GameObject Skin { get; }
    public float DeathTime { get; private set; } = -1;
    public float Start => frames[(next + Capacity - count) % Capacity].time;
    public float End => frames[(next + Capacity - 1) % Capacity].time;

    public KillcamTrack(PlayerAnimation player)
    {
        var controller = player.GetComponent<PlayerWeaponController>();
        rightSocket = SocketPose(controller.WeaponSocket);
        leftSocket = SocketPose(controller.LeftWeaponSocket);
        playerScale = player.transform.lossyScale.x;
        bodySettings = player.GetComponent<FirstPersonBody>();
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
            dual = player.LeftHeldGun != null,
            left = player.LeftHeldGun != null ? Read(player.LeftHeldGun) : Pose.identity,
            gun = hand != null ? Read(hand) : Pose.identity,
            gunScale = hand != null ? hand.lossyScale : Vector3.one
        };
        for (int i = 0; i < bones.Length; i++)
            poses[next * bones.Length + i] = Read(bones[i]);
        next = (next + 1) % Capacity;
        count = Mathf.Min(count + 1, Capacity);
    }

    public void RecordShot(int sequence, GunDefinition gun, Vector3 origin, Vector3 direction)
    {
        while (shots.Count > 0 && shots.Peek().time < Start) shots.Dequeue();
        shots.Enqueue(new Fire { time = Time.unscaledTime, sequence = sequence, gun = gun,
            origin = origin, direction = direction.normalized });
    }

    // El perdigon que coincide con la baja termina exactamente en el punto validado.
    public void ScheduleShots(Queue<Fire> playback, FinalKillcam.Shot kill, GunDefinition gun,
        float finalTime, float start)
    {
        Vector3 direction = (kill.Point - kill.Origin).normalized;
        int best = -1, index = 0;
        float bestDot = -2, recorded = 0;
        foreach (var item in shots)
        {
            float dot = Vector3.Dot(direction, item.direction);
            if (item.sequence == kill.Sequence && dot > bestDot)
            {
                best = index;
                bestDot = dot;
                recorded = item.time;
            }
            index++;
        }
        if (best < 0)
        {
            playback.Enqueue(new Fire { time = finalTime, sequence = kill.Sequence, gun = gun,
                origin = kill.Origin, direction = direction, decisive = true });
            return;
        }
        index = 0;
        foreach (var item in shots)
        {
            Fire fire = item;
            fire.decisive = index++ == best;
            fire.time = item.sequence == kill.Sequence ? finalTime : finalTime + (item.time - recorded);
            if (fire.time >= start && fire.time <= finalTime) playback.Enqueue(fire);
        }
    }

    public Vector3 Muzzle(int sequence, Vector3 fallback)
    {
        Transform tip = leftMuzzle != null && sequence % 2 == 0 ? leftMuzzle : muzzle;
        return tip != null ? tip.position : fallback;
    }

    private static Pose SocketPose(Transform socket) => socket == null
        ? Pose.identity : new Pose(socket.localPosition, socket.localRotation);

    public void PoseHands(int sequence, float kick)
    {
        Transform gun = leftHeld != null && sequence % 2 == 0 ? leftHeld : held;
        if (gun != null)
        {
            gun.localPosition -= Vector3.forward * (.05f * kick);
            gun.localRotation = Quaternion.Euler(-7 * kick, 0, 0) * gun.localRotation;
        }
        if (body != null) body.PoseReplay(view, shown, held, leftHeld);
    }

    private void PlaceWeapon(Transform gun, Pose socket)
    {
        gun.localPosition = playerScale * (socket.position + socket.rotation * shown.FirstPersonPosition);
        gun.localRotation = socket.rotation;
    }

    public void CreateCopy(Transform parent, Transform camera)
    {
        view = camera;
        model = Object.Instantiate(prefab, parent).transform;
        model.localScale = scale;
        var animator = model.GetComponent<Animator>();
        copies = new Transform[ids.Length];
        for (int i = 0; i < ids.Length; i++) copies[i] = animator.GetBoneTransform(ids[i]);
        animator.enabled = false;
        if (view != null)
        {
            if (bodySettings != null) body = bodySettings.CreateReplayBody(model.gameObject);
            else model.gameObject.SetActive(false);
        }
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
            {
                if (view != null && ids[i] == HumanBodyBones.Head) continue;
                Apply(copies[i], poses[a * bones.Length + i], poses[b * bones.Length + i], t);
            }

            if (shown != first.definition || first.dual != (leftHeld != null))
            {
                if (held != null) Object.Destroy(held.gameObject);
                if (leftHeld != null) Object.Destroy(leftHeld.gameObject);
                shown = first.definition;
                Transform parent = view != null ? view : model.parent;
                Vector3 gunScale = view != null && shown != null && shown.Prefab != null
                    ? shown.Prefab.transform.localScale * playerScale : first.gunScale;
                held = CreateWeapon(shown, parent, gunScale, out muzzle);
                leftHeld = CreateWeapon(first.dual ? shown : null, parent, gunScale, out leftMuzzle);
            }
            if (view != null)
            {
                if (held != null) PlaceWeapon(held, rightSocket);
                if (leftHeld != null) PlaceWeapon(leftHeld, leftSocket);
            }
            else
            {
                if (leftHeld != null) Apply(leftHeld, first.left, last.left, last.dual ? t : 0);
                if (held != null) Apply(held, first.gun, last.gun, first.definition == last.definition ? t : 0);
            }
        }
        return new Pose(Vector3.Lerp(first.eye.position, last.eye.position, t),
            Quaternion.Slerp(first.eye.rotation, last.eye.rotation, t));
    }

    private static Transform CreateWeapon(GunDefinition gun, Transform parent, Vector3 scale, out Transform tip)
    {
        tip = null;
        if (gun == null || gun.Prefab == null) return null;
        var copy = Object.Instantiate(gun.Prefab, parent);
        copy.name = gun.Prefab.name; // FindMuzzle resuelve la ruta desde la raiz del prefab.
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
        foreach (Animation animation in copy.GetComponentsInChildren<Animation>(true)) animation.enabled = false;
        copy.transform.localScale = scale;
        tip = PlayerWeaponController.FindMuzzle(copy, gun);
        return copy.transform;
    }

    private static Pose Read(Transform t) => new Pose(t.position, t.rotation);

    private static void Apply(Transform target, Pose a, Pose b, float t)
    {
        target.SetPositionAndRotation(Vector3.Lerp(a.position, b.position, t),
            Quaternion.Slerp(a.rotation, b.rotation, t));
    }
}
