using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerPunch : NetworkBehaviour
{
    [SerializeField] private float attackCooldown = 0.8f;
    [SerializeField] private float attackRange = 1.5f;
    [SerializeField] private float attackRadius = 0.8f;
    [SerializeField] private float punchSpeed = 7f;
    [SerializeField] private float upwardBoost = 3.5f;
    [SerializeField] private ClientNetworkAnimator clientNetworkAnimator;

    private PlayerRagdoll ragdoll;
    private float nextAttackTime;

    private void Awake()
    {
        ragdoll = GetComponent<PlayerRagdoll>();
        if (clientNetworkAnimator == null)
        {
            clientNetworkAnimator = GetComponent<ClientNetworkAnimator>();
        }
    }

    private void Update()
    {
        if (!IsOwner) return;
        if (GamePause.Instance != null && GamePause.Instance.IsPaused) return;
        if (Cursor.lockState != CursorLockMode.Locked) return;
        if (ragdoll != null && ragdoll.IsKnockedOut) return;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + attackCooldown;
            if (clientNetworkAnimator != null)
            {
                clientNetworkAnimator.SetTrigger("Punch");
            }
            TryHitServerRpc();
        }
    }

    [Rpc(SendTo.Server)]
    private void TryHitServerRpc()
    {
        if (ragdoll != null && ragdoll.IsKnockedOut) return;

        Vector3 hitPoint = transform.position + Vector3.up * 0.3f + transform.forward * attackRange;
        Collider[] hits = Physics.OverlapSphere(hitPoint, attackRadius);

        foreach (var col in hits)
        {
            NetworkObject target = col.GetComponentInParent<NetworkObject>();
            if (target == null || target == NetworkObject) continue;

            PlayerRagdoll targetRagdoll = target.GetComponent<PlayerRagdoll>();
            if (targetRagdoll != null && !targetRagdoll.IsKnockedOut)
            {
                Vector3 flatForward = transform.forward;
                flatForward.y = 0f;
                if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;
                flatForward.Normalize();

                Vector3 launchVelocity = flatForward * punchSpeed + Vector3.up * upwardBoost;
                targetRagdoll.TriggerRagdollClientRpc(target.transform.position, launchVelocity);
                break;
            }
        }
    }
}
