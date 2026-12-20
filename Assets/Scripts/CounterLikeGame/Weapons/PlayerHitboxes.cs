using UnityEngine;

/// <summary>
/// Hitboxes con la forma de la skin. Pone una capsula en cada hueso (torso, cadera, brazos y piernas)
/// y mueve la caja de la cabeza, asi lo que ves es a lo que le podes pegar.
///
/// Son triggers: no chocan con nada, solo los ven las balas. El CharacterController (la capsula
/// con la que el jugador choca contra el mapa) es mas grande que el cuerpo, por eso las balas
/// lo ignoran (ver IgnoreForBullets).
///
/// Existen en todos los clientes, pero el que cuenta es el Master Client, que hace el daño.
/// </summary>
[DefaultExecutionOrder(50)] // despues de PlayerAnimation, que deja lista la pose
public class PlayerHitboxes : MonoBehaviour
{
    [Header("Cabeza (el objeto Head del prefab)")]
    [SerializeField] private Transform headHitbox;
    [Tooltip("Cuanto mas arriba del hueso de la cabeza va el centro de la caja.")]
    [SerializeField] private float headOffset = 0.18f;
    [SerializeField] private Vector3 headSize = new Vector3(0.36f, 0.44f, 0.4f);

    [Header("Radios (metros)")]
    [SerializeField] private float torsoRadius = 0.25f;
    [SerializeField] private float hipsRadius = 0.22f;
    [SerializeField] private float thighRadius = 0.14f;
    [SerializeField] private float shinRadius = 0.12f;
    [SerializeField] private float upperArmRadius = 0.1f;
    [SerializeField] private float forearmRadius = 0.09f;

    private PlayerAnimation playerAnimation;
    private PlayerHealth health;
    private readonly System.Collections.Generic.List<Collider> capsules = new System.Collections.Generic.List<Collider>(10);
    private GameObject skin;
    private Transform headBone;

    /// <summary>true si una bala tiene que atravesar este collider.</summary>
    public static bool IgnoreForBullets(Collider hit)
    {
        // La capsula de movimiento no es una hitbox.
        if (hit is CharacterController || (PlayerRagdoll.Mask & (1 << hit.gameObject.layer)) != 0)
            return true;

        // De los triggers solo cuentan las hitboxes de los jugadores.
        return hit.isTrigger && hit.GetComponentInParent<PlayerHealth>() == null;
    }

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        playerAnimation = GetComponent<PlayerAnimation>();
        headHitbox.localScale = headSize;
    }

    private void LateUpdate()
    {
        // Si cambio la skin, las hitboxes viejas se borraron con ella: se arman de nuevo.
        if (skin != playerAnimation.Skin)
            CreateHitboxes();

        bool alive = !health.IsDead;
        if (capsules.Count > 0 && capsules[0].enabled != alive)
            foreach (Collider capsule in capsules)
                capsule.enabled = alive;

        if (!alive || headBone == null)
            return;

        headHitbox.position = headBone.position + headBone.up * (headOffset * transform.lossyScale.y);
        headHitbox.rotation = headBone.rotation;
    }

    private void CreateHitboxes()
    {
        capsules.Clear();
        skin = playerAnimation.Skin;
        headBone = null;
        if (skin == null)
            return;

        Animator animator = skin.GetComponent<Animator>();
        headBone = animator.GetBoneTransform(HumanBodyBones.Head);

        AddCapsule(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, torsoRadius);
        AddCapsule(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, hipsRadius);

        AddCapsule(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, thighRadius);
        AddCapsule(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, thighRadius);
        AddCapsule(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, shinRadius);
        AddCapsule(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, shinRadius);

        AddCapsule(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, upperArmRadius);
        AddCapsule(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, upperArmRadius);
        AddCapsule(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, forearmRadius);
        AddCapsule(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, forearmRadius);
    }

    /// <summary>Una capsula que va de un hueso a otro. Es hija del primero, asi se mueve con el.</summary>
    private void AddCapsule(Animator animator, HumanBodyBones from, HumanBodyBones to, float radius)
    {
        Transform start = animator.GetBoneTransform(from);
        Transform end = animator.GetBoneTransform(to);
        if (start == null || end == null)
            return;

        Vector3 direction = end.position - start.position;

        GameObject hitbox = new GameObject("Hitbox_" + from);
        hitbox.transform.position = start.position + direction * 0.5f;
        hitbox.transform.rotation = Quaternion.LookRotation(direction);
        // true = mantiene el tamaño en metros aunque el hueso este escalado.
        hitbox.transform.SetParent(start, true);

        CapsuleCollider capsule = hitbox.AddComponent<CapsuleCollider>();
        capsules.Add(capsule);
        capsule.isTrigger = true;
        capsule.direction = 2; // a lo largo del eje Z, que apunta al otro hueso
        capsule.radius = radius;
        capsule.height = direction.magnitude + radius * 2f;
    }
}
