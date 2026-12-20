using System.Collections.Generic;
using UnityEngine;
using Bone = UnityEngine.HumanBodyBones;

// Cada cliente simula la caida localmente. Los cuerpos tienen escala unitaria
// y no son hijos del jugador de Photon, que puede moverse al reaparecer.
internal sealed class PlayerRagdoll
{
    private const int Layer = 8; // Ragdoll en TagManager
    public const int Mask = 1 << Layer;

    private readonly GameObject root = new GameObject("Player ragdoll");
    private readonly List<Part> parts = new List<Part>(11);
    private readonly Animator animator;
    private readonly float size;

    private struct Part
    {
        public Transform bone;
        public Rigidbody body;
        public CharacterJoint joint;
    }

    public bool Active => root != null && root.activeSelf;

    public PlayerRagdoll(Animator animator)
    {
        this.animator = animator;
        root.SetActive(false);
        // Escala de referencia tomada de la pierna en reposo.
        size = Vector3.Distance(BoneAt(Bone.LeftUpperLeg).position, BoneAt(Bone.LeftLowerLeg).position);
        Rigidbody hips = Add(Bone.Hips, null, 12, .36f);
        Rigidbody spine = Add(Bone.Spine, hips, 18, .37f, Bone.Neck, 28, 25);
        Add(Bone.Head, spine, 5, .30f, null, 35, 30);
        AddPair(hips, Bone.LeftUpperLeg, Bone.LeftLowerLeg, Bone.LeftFoot, true);
        AddPair(hips, Bone.RightUpperLeg, Bone.RightLowerLeg, Bone.RightFoot, true);
        AddPair(spine, Bone.LeftUpperArm, Bone.LeftLowerArm, Bone.LeftHand, false);
        AddPair(spine, Bone.RightUpperArm, Bone.RightLowerArm, Bone.RightHand, false);
    }

    private Transform BoneAt(Bone bone) => animator.GetBoneTransform(bone);

    private void AddPair(Rigidbody parent, Bone upper, Bone lower, Bone end, bool leg)
    {
        Rigidbody limb = Add(upper, parent, leg ? 9 : 3, leg ? .23f : .16f, lower, 65, leg ? 40 : 75);
        Add(lower, limb, leg ? 5 : 2, leg ? .18f : .14f, end, 110, 12);
    }

    private Rigidbody Add(Bone id, Rigidbody parent, float mass, float radius,
        Bone? end = null, float twist = 0, float swing = 0)
    {
        // ModularMen asigna Hips al Root del suelo. La pelvis real es el padre de Spine.
        Transform bone = id == Bone.Hips ? BoneAt(Bone.Spine).parent : BoneAt(id);
        GameObject obj = new GameObject(id.ToString()) { layer = Layer };
        obj.transform.SetParent(root.transform, false);
        obj.transform.SetPositionAndRotation(bone.position, bone.rotation);
        Rigidbody body = obj.AddComponent<Rigidbody>();
        body.mass = mass;
        body.angularDamping = 3f;
        body.maxDepenetrationVelocity = 2f;
        body.solverIterations = 10;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.excludeLayers = Mask;

        if (end.HasValue)
        {
            Vector3 delta = BoneAt(end.Value).position - bone.position;
            Transform shape = new GameObject("Capsule") { layer = Layer }.transform;
            shape.SetParent(obj.transform, false);
            shape.SetPositionAndRotation(bone.position + delta * .5f, Quaternion.LookRotation(delta));
            CapsuleCollider capsule = shape.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = 2;
            capsule.radius = radius * size;
            capsule.height = delta.magnitude + capsule.radius;
        }
        else
        {
            SphereCollider sphere = obj.AddComponent<SphereCollider>();
            sphere.radius = radius * size;
            if (id == Bone.Head)
                sphere.center = bone.InverseTransformDirection(animator.transform.up) * sphere.radius * .8f;
        }

        CharacterJoint joint = null;
        if (parent != null)
        {
            joint = obj.AddComponent<CharacterJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = parent;
            joint.enableProjection = true;
            joint.projectionDistance = .04f;
            joint.enablePreprocessing = false;
            bool elbow = id == Bone.LeftLowerArm || id == Bone.RightLowerArm;
            joint.axis = bone.InverseTransformDirection(elbow ? animator.transform.up : animator.transform.right);
            joint.swingAxis = bone.InverseTransformDirection(animator.transform.forward);
            bool knee = id == Bone.LeftLowerLeg || id == Bone.RightLowerLeg;
            joint.lowTwistLimit = new SoftJointLimit { limit = knee ? -5f : -twist };
            joint.highTwistLimit = new SoftJointLimit { limit = twist };
            joint.swing1Limit = joint.swing2Limit = new SoftJointLimit { limit = swing };
        }
        parts.Add(new Part { bone = bone, body = body, joint = joint });
        return body;
    }

    public void Fall(Vector3 velocity)
    {
        foreach (Part part in parts)
        {
            part.body.transform.SetPositionAndRotation(part.bone.position, part.bone.rotation);
            if (part.joint != null)
                part.joint.connectedAnchor = part.joint.connectedBody.transform.InverseTransformPoint(part.bone.position);
        }
        animator.enabled = false;
        root.SetActive(true);
        foreach (Part part in parts)
        {
            part.body.linearVelocity = Vector3.ClampMagnitude(velocity, 6f);
            part.body.angularVelocity = Vector3.zero;
        }
        // Desequilibrar el torso incluso si el jugador estaba quieto.
        parts[1].body.AddForce(-animator.transform.forward * 2f, ForceMode.VelocityChange);
    }

    public void ApplyPose()
    {
        // De la cadera hacia las extremidades para respetar la jerarquia del FBX.
        foreach (Part part in parts)
            part.bone.SetPositionAndRotation(part.body.transform.position, part.body.transform.rotation);
    }

    public void ResetPose()
    {
        root.SetActive(false);
        animator.enabled = true;
        animator.Rebind();
    }

    public void Dispose() => Object.Destroy(root);
}
