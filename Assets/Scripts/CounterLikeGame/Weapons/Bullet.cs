using UnityEngine;
using Shooter.Rounds;

/// <summary>
/// Bala que viaja por el aire. NO es un objeto de red: cada cliente crea su propia copia
/// cuando llega el RPC del Master Client (ver GunCombatAuthority).
/// Solo la copia del Master Client tiene canDamage = true y es la unica que hace daño,
/// las demas son solo visuales.
///
/// Para no atravesar paredes cuando va muy rapido, en cada frame tira un raycast
/// desde donde estaba hasta donde va a estar.
///
/// Las balas salen de un pool (BulletPool): al terminar no se destruyen, se apagan
/// y se guardan para el proximo disparo. Por eso Launch() tiene que reiniciar TODO.
/// </summary>
public class Bullet : MonoBehaviour
{
    [SerializeField] private float maxLifeTime = 3f;

    /// <summary>De que prefab salio (lo usa BulletPool para saber en que fila guardarla).</summary>
    public Bullet SourcePrefab { get; set; }

    private TrailRenderer trail;

    // La bala de verdad sale del centro de la camara (asi pega donde apunta la mira), pero se DIBUJA
    // saliendo de la punta del arma. visualOffset es la diferencia, y se va achicando hasta juntarse.
    private const float JoinDistance = 8f;
    private Vector3 realPosition;
    private Vector3 shotOrigin;
    private Vector3 visualOffset;
    private float travelled;

    private Vector3 velocity;
    private float gravity;
    private float distanceLeft;
    private float lifeTimer;

    private Transform shooter;
    private GunDefinition gun;
    private LayerMask hitMask;
    private bool canDamage;
    private int shooterActor;
    private int shotSequence;
    private float damageMultiplier;
    private int match;
    private int round;

    private void Awake()
    {
        trail = GetComponent<TrailRenderer>();
    }

    /// <summary>
    /// Se llama cada vez que se dispara esta bala (nueva o reusada del pool).
    /// Reinicia todos los valores, porque una bala reusada trae los del disparo anterior.
    /// </summary>
    public void Launch(GunDefinition gunUsed, Vector3 direction, Vector3 visualStart, Transform shooterRoot,
        LayerMask mask, bool doesDamage, int actorNumber, int sequence, float multiplier = 1f,
        int matchIndex = 0, int roundNumber = 0)
    {
        gun = gunUsed;
        velocity = direction.normalized * gun.ProjectileSpeed;
        gravity = gun.ProjectileGravity;
        distanceLeft = gun.Range;
        lifeTimer = 0f;
        shooter = shooterRoot;
        hitMask = mask;
        canDamage = doesDamage;
        shooterActor = actorNumber;
        shotSequence = sequence;
        damageMultiplier = multiplier;
        match = matchIndex;
        round = roundNumber;

        shotOrigin = realPosition = transform.position;
        visualOffset = visualStart - realPosition;
        travelled = 0f;
        transform.position = visualStart;

        transform.rotation = Quaternion.LookRotation(velocity);

        // Si no, la estela dibujaria una linea desde donde termino el disparo anterior.
        if (trail != null)
            trail.Clear();
    }

    private void Update()
    {
        if (gun == null || match != RoundCombatContext.MatchIndex || round != RoundCombatContext.Number ||
            (canDamage && !RoundCombatContext.CanPlay(shooterActor)))
        {
            BulletPool.Return(this);
            return;
        }

        float dt = Time.deltaTime;
        lifeTimer += dt;

        velocity.y -= gravity * dt;
        Vector3 step = velocity * dt;
        float stepLength = step.magnitude;

        RaycastHit hit;
        if (FindHit(step, stepLength, out hit))
        {
            OnHit(hit);
            return;
        }

        realPosition += step;
        travelled += stepLength;
        float join = Mathf.Clamp01(travelled / JoinDistance);
        transform.position = realPosition + visualOffset * (1f - join);
        if (velocity.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(velocity);

        distanceLeft -= stepLength;
        if (distanceLeft <= 0f || lifeTimer >= maxLifeTime)
            BulletPool.Return(this); // en vez de Destroy: se guarda para reusar
    }

    /// <summary>Busca el primer collider en el camino de este frame que no sea del que disparo.</summary>
    private bool FindHit(Vector3 step, float stepLength, out RaycastHit closestHit)
    {
        closestHit = new RaycastHit();
        if (stepLength <= 0f)
            return false;

        RaycastHit[] hits = Physics.RaycastAll(realPosition, step / stepLength, stepLength,
            hitMask, QueryTriggerInteraction.Collide);

        bool found = false;
        float closestDistance = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            if (PlayerHitboxes.IgnoreForBullets(hits[i].collider))
                continue;

            Transform hitTransform = hits[i].collider.transform;
            if (shooter != null && (hitTransform == shooter || hitTransform.IsChildOf(shooter)))
                continue;

            if (hits[i].distance < closestDistance)
            {
                closestDistance = hits[i].distance;
                closestHit = hits[i];
                found = true;
            }
        }

        return found;
    }

    private void OnHit(RaycastHit hit)
    {
        if (canDamage)
        {
            PlayerHealth target = hit.collider.GetComponentInParent<PlayerHealth>();
            if (target != null)
            {
                bool headshot = target.IsHeadshot(hit.collider);
                float damage = gun.BaseDamage * damageMultiplier;
                if (headshot)
                    damage *= gun.HeadshotMultiplier;

                target.ApplyDamageFromMaster(damage, shooterActor, shotSequence, match, round, -velocity.normalized, hit.point, shotOrigin, gun);
            }
        }

        GameObject impact = gun.Effects.Impact;
        if (impact != null)
        {
            GameObject instance = Instantiate(impact, hit.point, Quaternion.LookRotation(hit.normal));
            Destroy(instance, 3f);
        }

        BulletPool.Return(this); // en vez de Destroy: se guarda para reusar
    }
}
