using UnityEngine;

/// <summary>
/// El cuerpo que ve el propio jugador: pecho, piernas y brazos.
/// Solo existe para el jugador local: no pasa nada por Photon.
///
/// Es otra copia de la skin. No tiene animaciones propias: en cada frame copia la pose,
/// hueso por hueso, del cuerpo normal (el de PlayerAnimation, que sigue invisible y hace la sombra).
/// Despues de copiar:
/// - achica a cero el hueso del cuello, asi desaparece la cabeza (taparia la camara).
/// - acomoda el cuerpo para que el cuello quede justo detras de la camara.
/// - si hay un arma, lleva las manos hasta la empuñadura (IK). Sin arma, los brazos
///   se mueven como en la animacion.
/// </summary>
[DefaultExecutionOrder(100)] // despues de PlayerAnimation y WeaponSway, que dejan lista la pose y el arma
public class FirstPersonBody : MonoBehaviour
{
    [Header("Posicion del cuerpo")]
    [Tooltip("Cuanto mas atras de la camara queda el cuello mirando al frente.")]
    [SerializeField] private float neckBack = 0.12f;
    [Tooltip("Lo mismo mirando totalmente para abajo (como al adelantar la cabeza para mirarse los pies).")]
    [SerializeField] private float neckBackLookingDown = 0.4f;
    [Tooltip("El cuello nunca queda mas cerca que esto por debajo de la camara.")]
    [SerializeField] private float minNeckDistance = 0.25f;
    [Tooltip("Tapa del cuello en metros. Sin la cabeza, el cuello de la ropa se veria hueco.")]
    [SerializeField] private Vector3 neckCapSize = new Vector3(0.23f, 0.06f, 0.23f);

    [Header("Como agarra cada mano")]
    [SerializeField] private HandGrip rifleRight;
    [SerializeField] private HandGrip rifleLeft;
    [SerializeField] private HandGrip pistolRight;
    [SerializeField] private HandGrip pistolLeft;
    [Tooltip("Mano izquierda cuando tiene su propia pistola (doble).")]
    [SerializeField] private HandGrip dualLeft;
    [Tooltip("Tamaño de la mano con un arma (las armas en primera persona son mas chicas que el cuerpo).")]
    [SerializeField] private float handScale = 0.8f;

    private PlayerMovement movement;
    private PlayerAnimation playerAnimation;
    private PlayerWeaponController weapon;
    private PlayerHealth health;

    private GameObject sourceSkin;
    private GameObject body;

    // El mismo hueso esta en la misma posicion de las dos listas (son dos copias del mismo modelo).
    private Transform[] sourceBones;
    private Transform[] bodyBones;

    private Transform neck;
    private Transform leftUpperArm;
    private Transform leftLowerArm;
    private Transform leftHand;
    private Transform rightUpperArm;
    private Transform rightLowerArm;
    private Transform rightHand;

    // 15 huesos por mano (3 por dedo): pulgar, indice, medio, anular y meñique, en ese orden.
    private Transform[] leftFingers;
    private Transform[] rightFingers;
    // La mano abierta del modelo original: desde ahi se cierran los dedos.
    private Quaternion[] leftOpen;
    private Quaternion[] rightOpen;

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        playerAnimation = GetComponent<PlayerAnimation>();
        weapon = GetComponent<PlayerWeaponController>();
        health = GetComponent<PlayerHealth>();
    }

    private void Start()
    {
        if (!movement.IsLocal)
            enabled = false;
    }

    private void LateUpdate()
    {
        // Si cambio la skin, se arma de nuevo.
        if (sourceSkin != playerAnimation.Skin)
            CreateBody();

        if (body == null)
            return;

        body.SetActive(!health.IsDead);
        if (health.IsDead)
            return;

        CopyPose();
        PlaceUnderCamera(movement.CameraPivot);
        PlaceHands(weapon.CurrentGun, weapon.RightVisual, weapon.IsDual ? weapon.LeftVisual : null);
    }

    // =====================================================================
    // Crear el cuerpo
    // =====================================================================

    private void CreateBody()
    {
        if (body != null)
            Destroy(body);

        body = null;
        sourceSkin = playerAnimation.Skin;
        if (sourceSkin == null)
            return;

        // Copiamos el modelo original (no el objeto de la escena, que puede tener un arma en la mano).
        body = Instantiate(playerAnimation.SkinPrefab, sourceSkin.transform.parent);
        body.name = "FirstPersonBody";
        body.transform.localScale = sourceSkin.transform.localScale;

        PrepareBody();
    }

    // La repeticion ya tiene la pose grabada. Solo necesita el ajuste de cuerpo y manos.
    internal FirstPersonBody CreateReplayBody(GameObject model)
    {
        var replay = model.AddComponent<FirstPersonBody>();
        replay.enabled = false;
        replay.body = model;
        replay.rifleRight = rifleRight;
        replay.rifleLeft = rifleLeft;
        replay.pistolRight = pistolRight;
        replay.pistolLeft = pistolLeft;
        replay.dualLeft = dualLeft;
        replay.handScale = handScale;
        replay.neckBack = neckBack;
        replay.neckBackLookingDown = neckBackLookingDown;
        replay.minNeckDistance = minNeckDistance;
        replay.neckCapSize = neckCapSize;
        replay.PrepareBody();
        return replay;
    }

    internal void PoseReplay(Transform view, GunDefinition gun, Transform right, Transform left)
    {
        PlaceUnderCamera(view);
        PlaceHands(gun, right, left);
    }

    private void PrepareBody()
    {
        Animator animator = body.GetComponent<Animator>();
        neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        leftFingers = GetFingers(animator, HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftLittleDistal);
        rightFingers = GetFingers(animator, HumanBodyBones.RightThumbProximal, HumanBodyBones.RightLittleDistal);
        leftOpen = GetRotations(leftFingers);
        rightOpen = GetRotations(rightFingers);
        animator.enabled = false; // la pose la copiamos nosotros

        Renderer[] renderers = body.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            // La sombra ya la hace el cuerpo normal, que esta completo.
            renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            if (renderers[i].name.EndsWith("_Head"))
                renderers[i].enabled = false;
        }

        if (sourceSkin != null) FindBones();
        CreateNeckCap(renderers);
        neck.localScale = Vector3.zero;
    }

    /// <summary>Los huesos de los dedos estan seguidos en la lista HumanBodyBones de Unity.</summary>
    private Transform[] GetFingers(Animator animator, HumanBodyBones first, HumanBodyBones last)
    {
        int count = (int)last - (int)first + 1;
        Transform[] fingers = new Transform[count];
        for (int i = 0; i < count; i++)
            fingers[i] = animator.GetBoneTransform((HumanBodyBones)((int)first + i));

        return fingers;
    }

    private Quaternion[] GetRotations(Transform[] bones)
    {
        Quaternion[] rotations = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] != null)
                rotations[i] = bones[i].localRotation;
        }

        return rotations;
    }

    /// <summary>Arma las dos listas de huesos en el mismo orden.</summary>
    private void FindBones()
    {
        bodyBones = body.GetComponentsInChildren<Transform>(true);
        sourceBones = new Transform[bodyBones.Length];

        Transform[] all = sourceSkin.GetComponentsInChildren<Transform>(true);
        for (int i = 1; i < bodyBones.Length; i++)
        {
            for (int j = 1; j < all.Length; j++)
            {
                if (all[j].name == bodyBones[i].name)
                {
                    sourceBones[i] = all[j];
                    break;
                }
            }
        }
    }

    /// <summary>Una esfera aplastada adentro del cuello de la ropa, del mismo material.</summary>
    private void CreateNeckCap(Renderer[] renderers)
    {
        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cap.name = "NeckCap";
        cap.GetComponent<Collider>().enabled = false; // que no frene las balas
        Destroy(cap.GetComponent<Collider>());

        // Va en el padre del cuello (el pecho), porque el cuello lo achicamos a cero.
        Transform chest = neck.parent;
        cap.transform.SetParent(chest, false);
        cap.transform.position = neck.position;
        cap.transform.localScale = neckCapSize * transform.lossyScale.x / chest.lossyScale.x; // los huesos estan escalados

        Renderer capRenderer = cap.GetComponent<Renderer>();
        capRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i].name.EndsWith("_Body"))
                capRenderer.sharedMaterial = renderers[i].sharedMaterial;
        }
    }

    // =====================================================================
    // Pose y posicion
    // =====================================================================

    private void CopyPose()
    {
        body.transform.localPosition = sourceSkin.transform.localPosition;
        body.transform.localRotation = sourceSkin.transform.localRotation;

        // Empieza en 1: el 0 es el objeto principal, que ya se acomodo arriba.
        for (int i = 1; i < bodyBones.Length; i++)
        {
            if (sourceBones[i] == null)
                continue;

            bodyBones[i].localPosition = sourceBones[i].localPosition;
            bodyBones[i].localRotation = sourceBones[i].localRotation;
        }
    }

    private void PlaceUnderCamera(Transform view)
    {
        Vector3 cameraPosition = view.position;

        // 0 = mirando al frente (o arriba), 1 = mirando totalmente para abajo.
        float pitch = view.eulerAngles.x;
        if (pitch > 180f)
            pitch = 0f; // Unity da 0..360: de 270 a 360 es mirando para arriba
        float lookingDown = Mathf.Clamp01(pitch / 89f);

        float back = Mathf.Lerp(neckBack, neckBackLookingDown, lookingDown);

        // transform solo gira a los costados, asi que mirar para abajo no inclina el cuerpo.
        Vector3 wantedNeck = cameraPosition - transform.forward * back;
        wantedNeck.y = Mathf.Min(neck.position.y, cameraPosition.y - minNeckDistance);

        body.transform.position += wantedNeck - neck.position;
    }

    // =====================================================================
    // Manos (IK)
    // =====================================================================

    private void PlaceHands(GunDefinition definition, Transform rightGun, Transform leftGun)
    {

        // Sin arma, o mirando por la mira del sniper (el arma se esconde): brazos de la animacion.
        if (rightGun == null || !rightGun.gameObject.activeInHierarchy)
        {
            rightHand.localScale = Vector3.one;
            leftHand.localScale = Vector3.one;
            return;
        }

        if (definition.Type != GunType.Pistol)
        {
            PlaceRightHand(rightGun, rifleRight, definition);
            PlaceLeftHand(rightGun, rifleLeft, definition);
            return;
        }

        PlaceRightHand(rightGun, pistolRight, definition);

        if (leftGun != null)
            PlaceLeftHand(leftGun, dualLeft, definition);
        else
            PlaceLeftHand(rightGun, pistolLeft, definition);
    }

    private void PlaceRightHand(Transform gun, HandGrip grip, GunDefinition definition)
    {
        Vector3 position = grip.position + definition.RightHandOffset;
        BendArm(rightUpperArm, rightLowerArm, rightHand, gun.position + gun.rotation * position);
        PoseHand(rightHand, rightFingers, rightOpen, gun, grip);
    }

    private void PlaceLeftHand(Transform gun, HandGrip grip, GunDefinition definition)
    {
        Vector3 position = grip.position + definition.LeftHandOffset;
        BendArm(leftUpperArm, leftLowerArm, leftHand, gun.position + gun.rotation * position);
        PoseHand(leftHand, leftFingers, leftOpen, gun, grip);
    }

    /// <summary>Gira la muñeca y cierra los dedos.</summary>
    private void PoseHand(Transform hand, Transform[] fingers, Quaternion[] open, Transform gun, HandGrip grip)
    {
        hand.rotation = gun.rotation * Quaternion.Euler(grip.rotation);
        hand.localScale = Vector3.one * handScale;

        for (int i = 0; i < fingers.Length; i++)
        {
            if (fingers[i] == null)
                continue;

            int finger = i / 3; // 0 = pulgar, 1 = indice, 2 a 4 = los demas
            int joint = i % 3;  // 0 = la base del dedo, 2 = la punta

            if (finger == 0)
            {
                // El pulgar gira mas en la base que en la punta.
                float amount = joint == 0 ? 1f : 0.5f;
                fingers[i].localRotation = open[i] * Quaternion.Euler(grip.thumbRotation * amount);
                continue;
            }

            // Los dedos se doblan hacia la palma girando en X negativo.
            float curl = finger == 1 ? grip.indexCurl : grip.fingersCurl;
            fingers[i].localRotation = open[i] * Quaternion.Euler(-curl, 0f, 0f);
        }
    }

    /// <summary>
    /// IK de dos huesos: hombro, codo y mano forman un triangulo. Sabemos cuanto miden los dos
    /// huesos y a que distancia esta el objetivo, asi que el angulo del codo sale del teorema del coseno.
    /// </summary>
    private void BendArm(Transform upperArm, Transform lowerArm, Transform hand, Vector3 target)
    {
        float upperLength = Vector3.Distance(upperArm.position, lowerArm.position);
        float lowerLength = Vector3.Distance(lowerArm.position, hand.position);
        float armLength = (upperLength + lowerLength) * 0.98f;

        // Si el brazo no llega, adelantamos el hombro lo que falte.
        Vector3 toTarget = target - upperArm.position;
        if (toTarget.magnitude > armLength)
            upperArm.position += toTarget.normalized * (toTarget.magnitude - armLength);

        // 1) Doblar el codo hasta que la mano quede a la distancia justa.
        float distance = Vector3.Distance(upperArm.position, target);
        float cosine = (upperLength * upperLength + lowerLength * lowerLength - distance * distance)
                       / (2f * upperLength * lowerLength);
        float wantedAngle = Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;

        Vector3 elbowToShoulder = upperArm.position - lowerArm.position;
        Vector3 elbowToHand = hand.position - lowerArm.position;
        float currentAngle = Vector3.Angle(elbowToShoulder, elbowToHand);
        Vector3 axis = Vector3.Cross(elbowToShoulder, elbowToHand).normalized;
        lowerArm.rotation = Quaternion.AngleAxis(wantedAngle - currentAngle, axis) * lowerArm.rotation;

        // 2) Girar el hombro para que la mano apunte al objetivo.
        Quaternion turn = Quaternion.FromToRotation(hand.position - upperArm.position, target - upperArm.position);
        upperArm.rotation = turn * upperArm.rotation;
    }
}
