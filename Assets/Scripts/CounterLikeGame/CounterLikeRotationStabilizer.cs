using Photon.Pun;
using UnityEngine;

/// <summary>
/// Removes physics-induced angular velocity from the locally owned test avatar.
/// Intentional yaw still comes from NetworkFirstPersonController.MoveRotation.
/// </summary>
[DefaultExecutionOrder(10000)]
[RequireComponent(typeof(PhotonView))]
[RequireComponent(typeof(Rigidbody))]
public sealed class CounterLikeRotationStabilizer : MonoBehaviourPun
{
    private Rigidbody body;

    private bool IsLocalPlayer => !PhotonNetwork.InRoom || photonView.IsMine;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        if (!IsLocalPlayer || body.isKinematic)
            return;

        // The first-person controller rotates explicitly with MoveRotation. Any
        // remaining angular velocity is physical torque and would accumulate as yaw.
        body.angularVelocity = Vector3.zero;
    }
}
