using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

public class PlayerRagdoll : NetworkBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private CharacterController controller;
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private Rigidbody hipsRigidbody;
    [SerializeField] private Transform cameraPivot;
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private float ragdollDuration = 2.0f;
    [SerializeField] private float getUpBlendDuration = 0.35f;

    public bool IsKnockedOut => isRagdoll || isBlending;
    public Vector3 SpawnPosition => initialSpawnPosition;

    private static readonly Dictionary<Transform, PlayerRagdoll> RootLookup = new Dictionary<Transform, PlayerRagdoll>();

    private NetworkTransform networkTransform;
    private NetworkVariable<Vector3> syncedHipsPos = new NetworkVariable<Vector3>(
        default,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private Rigidbody[] ragdollBodies;
    private Collider[] ragdollColliders;
    private Collider[] extraRootColliders;
    private CharacterJoint[] ragdollJoints;
    private Transform[] ragdollBones;

    private Vector3[] defaultBoneLocalPositions;
    private Quaternion[] defaultBoneLocalRotations;
    private Vector3[] savedBoneLocalPositions;
    private Quaternion[] savedBoneLocalRotations;
    private Vector3[] targetBoneLocalPositions;
    private Quaternion[] targetBoneLocalRotations;
    private readonly List<CharacterController> ignoredControllers = new List<CharacterController>();

    private Vector3 defaultCameraLocalPos;
    private Vector3 defaultBlobLocalPos;
    private Quaternion defaultBlobLocalRot;
    private Vector3 initialSpawnPosition;

    private Vector3 serverHipsTarget;
    private Vector3 pendingStandPos;
    private bool hasServerSync;
    private bool isRagdoll;
    private bool isBlending;
    private float blendElapsed;
    private float lastRespawnTime = -10f;

    public static PlayerRagdoll FindFromCollider(Collider col)
    {
        if (col == null) return null;

        PlayerRagdoll direct = col.GetComponentInParent<PlayerRagdoll>();
        if (direct != null) return direct;

        Transform root = col.transform.root;
        if (root != null && RootLookup.TryGetValue(root, out PlayerRagdoll found))
            return found;

        return null;
    }

    private void Awake()
    {
        networkTransform = GetComponent<NetworkTransform>();
        initialSpawnPosition = transform.position;

        defaultCameraLocalPos = cameraPivot.localPosition;
        defaultBlobLocalPos = animator.transform.localPosition;
        defaultBlobLocalRot = animator.transform.localRotation;

        ragdollBodies = animator.GetComponentsInChildren<Rigidbody>();
        ragdollColliders = animator.GetComponentsInChildren<Collider>();
        ragdollJoints = animator.GetComponentsInChildren<CharacterJoint>();
        ragdollBones = hipsRigidbody.GetComponentsInChildren<Transform>();

        // Отключаем лишние коллайдеры на корне (например, оставшийся CapsuleCollider),
        // чтобы не оставался "невидимый столб" и ragdoll не взрывался при спауне внутри него.
        var rootCols = GetComponents<Collider>();
        var extras = new List<Collider>();
        foreach (var col in rootCols)
        {
            if (col == null || col == controller) continue;
            col.enabled = false;
            extras.Add(col);
        }
        extraRootColliders = extras.ToArray();

        defaultBoneLocalPositions = new Vector3[ragdollBones.Length];
        defaultBoneLocalRotations = new Quaternion[ragdollBones.Length];
        savedBoneLocalPositions = new Vector3[ragdollBones.Length];
        savedBoneLocalRotations = new Quaternion[ragdollBones.Length];
        targetBoneLocalPositions = new Vector3[ragdollBones.Length];
        targetBoneLocalRotations = new Quaternion[ragdollBones.Length];

        for (int i = 0; i < ragdollBones.Length; i++)
        {
            defaultBoneLocalPositions[i] = ragdollBones[i].localPosition;
            defaultBoneLocalRotations[i] = ragdollBones[i].localRotation;
        }

        foreach (var joint in ragdollJoints)
        {
            joint.enableProjection = true;
            joint.projectionDistance = 0.05f;
            joint.projectionAngle = 15f;
        }

        foreach (var rb in ragdollBodies)
        {
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.linearDamping = 0.5f;
            rb.angularDamping = 2f;
            rb.maxDepenetrationVelocity = 10f;
            rb.isKinematic = true;
        }

        foreach (var cl in ragdollColliders)
        {
            cl.enabled = false;
        }

        RootLookup[transform] = this;
        if (animator != null)
        {
            RootLookup[animator.transform] = this;
        }
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        initialSpawnPosition = transform.position;
        syncedHipsPos.OnValueChanged += OnSyncedHipsChanged;
    }

    public override void OnNetworkDespawn()
    {
        syncedHipsPos.OnValueChanged -= OnSyncedHipsChanged;
        base.OnNetworkDespawn();
    }

    public override void OnDestroy()
    {
        RootLookup.Remove(transform);
        if (animator != null)
        {
            RootLookup.Remove(animator.transform);
            if (animator.transform.parent == null)
            {
                Destroy(animator.gameObject);
            }
        }
        base.OnDestroy();
    }

    private void OnSyncedHipsChanged(Vector3 prev, Vector3 next)
    {
        serverHipsTarget = next;
        hasServerSync = true;
    }

    private float GetFootOffset()
    {
        if (controller == null) return 1.0f;
        return controller.height * 0.5f + controller.skinWidth - controller.center.y;
    }

    [Rpc(SendTo.ClientsAndHost)]
    public void TriggerRagdollClientRpc(Vector3 startPos, Vector3 launchVelocity)
    {
        if (isRagdoll || isBlending) return;

        StopAllCoroutines();
        MoveRoot(startPos);
        EnableRagdoll();

        if (IsServer)
        {
            syncedHipsPos.Value = hipsRigidbody.position;
        }

        foreach (var rb in ragdollBodies)
        {
            rb.AddForce(launchVelocity, ForceMode.VelocityChange);
        }

        if (IsServer)
        {
            StartCoroutine(GetUpAfterDelay(ragdollDuration));
        }
    }

    public void RequestRespawn(Vector3 targetPos)
    {
        if (Time.time - lastRespawnTime < 0.5f) return;
        lastRespawnTime = Time.time;

        if (!IsSpawned)
        {
            PerformImmediateRespawn(targetPos);
            return;
        }

        if (isRagdoll || isBlending)
        {
            if (IsServer)
            {
                ForceRespawnClientRpc(targetPos);
            }
            else if (IsOwner)
            {
                RequestRespawnServerRpc(targetPos);
            }
        }
        else if (IsOwner)
        {
            PerformImmediateRespawn(targetPos);
        }
    }

    [Rpc(SendTo.Server)]
    private void RequestRespawnServerRpc(Vector3 targetPos)
    {
        ForceRespawnClientRpc(targetPos);
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void ForceRespawnClientRpc(Vector3 targetPos)
    {
        PerformImmediateRespawn(targetPos);
    }

    private void PerformImmediateRespawn(Vector3 targetPos)
    {
        StopAllCoroutines();
        RestoreIgnoredCollisions();

        isRagdoll = false;
        isBlending = false;
        hasServerSync = false;

        foreach (var rb in ragdollBodies)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        foreach (var cl in ragdollColliders)
        {
            cl.enabled = false;
        }
        foreach (var col in extraRootColliders)
        {
            if (col != null) col.enabled = false;
        }

        if (controller != null) controller.enabled = false;
        if (movement != null) movement.ResetVerticalVelocity();

        MoveRoot(targetPos);

        if (animator != null)
        {
            animator.transform.SetParent(transform);
            animator.transform.localPosition = defaultBlobLocalPos;
            animator.transform.localRotation = defaultBlobLocalRot;

            for (int i = 0; i < ragdollBones.Length; i++)
            {
                ragdollBones[i].localPosition = defaultBoneLocalPositions[i];
                ragdollBones[i].localRotation = defaultBoneLocalRotations[i];
            }

            animator.enabled = true;
            animator.SetFloat("Speed", 0f);
            animator.Update(0f);
        }

        if (cameraPivot != null)
        {
            cameraPivot.localPosition = defaultCameraLocalPos;
        }

        if (controller != null) controller.enabled = true;
        if (movement != null) movement.enabled = true;
        Physics.SyncTransforms();
    }

    private void MoveRoot(Vector3 pos)
    {
        if (networkTransform != null && networkTransform.CanCommitToTransform)
        {
            networkTransform.Teleport(pos, transform.rotation, transform.localScale);
        }
        else
        {
            transform.position = pos;
        }
        Physics.SyncTransforms();
    }

    private void EnableRagdoll()
    {
        isRagdoll = true;
        isBlending = false;
        hasServerSync = false;

        animator.enabled = false;
        controller.enabled = false;
        if (movement != null)
        {
            movement.ResetVerticalVelocity();
            movement.enabled = false;
        }

        foreach (var col in extraRootColliders)
        {
            if (col != null) col.enabled = false;
        }

        animator.transform.SetParent(null, true);

        foreach (var cl in ragdollColliders)
        {
            cl.enabled = true;
        }
        IgnoreAllCharacterControllers();

        foreach (var rb in ragdollBodies)
        {
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private void IgnoreAllCharacterControllers()
    {
        RestoreIgnoredCollisions();
        var controllers = FindObjectsByType<CharacterController>(FindObjectsSortMode.None);
        foreach (var cc in controllers)
        {
            if (cc == null || !cc.enabled || cc == controller) continue;
            ignoredControllers.Add(cc);
            foreach (var cl in ragdollColliders)
            {
                Physics.IgnoreCollision(cl, cc, true);
            }
        }
    }

    private void RestoreIgnoredCollisions()
    {
        foreach (var cc in ignoredControllers)
        {
            if (cc == null || !cc.enabled) continue;
            foreach (var cl in ragdollColliders)
            {
                Physics.IgnoreCollision(cl, cc, false);
            }
        }
        ignoredControllers.Clear();
    }

    private void FixedUpdate()
    {
        if (!isRagdoll) return;

        if (IsServer)
        {
            syncedHipsPos.Value = hipsRigidbody.position;
        }
        else if (hasServerSync)
        {
            Vector3 fullDiff = serverHipsTarget - hipsRigidbody.position;

            // Если физика на клиенте сильно разошлась с сервером — подтягиваем весь ragdoll
            if (fullDiff.magnitude > 2.5f)
            {
                foreach (var rb in ragdollBodies)
                {
                    rb.MovePosition(rb.position + fullDiff * 0.5f);
                }
                return;
            }

            // Плавная коррекция по горизонтали (и вверх, если клиент провалился ниже сервера)
            Vector3 diff = fullDiff;
            if (diff.y < 0.35f) diff.y = 0f;

            if (diff.magnitude > 0.25f)
            {
                Vector3 correction = Vector3.ClampMagnitude(diff * 10f, 10f);
                foreach (var rb in ragdollBodies)
                {
                    rb.AddForce(correction, ForceMode.Acceleration);
                }
            }
        }
    }

    private IEnumerator GetUpAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        if (!isRagdoll) yield break;

        Vector3 landedPos = hipsRigidbody.position;
        float footOffset = GetFootOffset();
        float standY = landedPos.y + footOffset;

        foreach (var cl in ragdollColliders)
        {
            cl.enabled = false;
        }

        if (Physics.Raycast(landedPos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 12f, groundMask, QueryTriggerInteraction.Ignore))
        {
            standY = hit.point.y + footOffset;
        }

        StartGetUpClientRpc(new Vector3(landedPos.x, standY, landedPos.z));
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void StartGetUpClientRpc(Vector3 standPos)
    {
        if (!isRagdoll && !isBlending) return;

        pendingStandPos = standPos;
        float footOffset = GetFootOffset();

        Vector3 savedCamWorldPos = cameraPivot != null ? cameraPivot.position : Vector3.zero;
        Vector3 hipsOffset = hipsRigidbody.position - standPos;
        hipsOffset.x = Mathf.Clamp(hipsOffset.x, -1f, 1f);
        hipsOffset.z = Mathf.Clamp(hipsOffset.z, -1f, 1f);
        hipsOffset.y = Mathf.Clamp(hipsOffset.y, -footOffset + 0.15f, 0.5f);
        Quaternion hipsWorldRot = hipsRigidbody.rotation;

        RestoreIgnoredCollisions();

        foreach (var rb in ragdollBodies)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        foreach (var cl in ragdollColliders)
        {
            cl.enabled = false;
        }

        if (movement != null)
        {
            movement.ResetVerticalVelocity();
        }

        MoveRoot(standPos);

        animator.transform.SetParent(transform);
        animator.transform.localPosition = defaultBlobLocalPos;
        animator.transform.localRotation = defaultBlobLocalRot;

        // 1. Запоминаем лежачую позу костей
        hipsRigidbody.transform.position = standPos + hipsOffset;
        hipsRigidbody.transform.rotation = hipsWorldRot;
        for (int i = 0; i < ragdollBones.Length; i++)
        {
            savedBoneLocalPositions[i] = ragdollBones[i].localPosition;
            savedBoneLocalRotations[i] = ragdollBones[i].localRotation;
        }

        // 2. Сбрасываем в стартовый стоячий скелет и снимаем кадр из Animator
        for (int i = 0; i < ragdollBones.Length; i++)
        {
            ragdollBones[i].localPosition = defaultBoneLocalPositions[i];
            ragdollBones[i].localRotation = defaultBoneLocalRotations[i];
        }
        animator.enabled = true;
        animator.SetFloat("Speed", 0f);
        animator.Update(0f);
        for (int i = 0; i < ragdollBones.Length; i++)
        {
            targetBoneLocalPositions[i] = ragdollBones[i].localPosition;
            targetBoneLocalRotations[i] = ragdollBones[i].localRotation;
        }

        // 3. Возвращаем лежачую позу для плавного старта перехода
        for (int i = 0; i < ragdollBones.Length; i++)
        {
            ragdollBones[i].localPosition = savedBoneLocalPositions[i];
            ragdollBones[i].localRotation = savedBoneLocalRotations[i];
        }

        if (cameraPivot != null)
        {
            cameraPivot.position = savedCamWorldPos;
        }

        isRagdoll = false;
        isBlending = true;
        blendElapsed = 0f;
    }

    private void LateUpdate()
    {
        if (isBlending)
        {
            // Пока Owner шлёт свой Teleport по сети, держим не-владельца в точке подъёма,
            // чтобы старые пакеты NetworkTransform не откидывали тело назад.
            if (!IsOwner)
            {
                transform.position = pendingStandPos;
            }

            float t = Mathf.Clamp01(blendElapsed / getUpBlendDuration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            for (int i = 0; i < ragdollBones.Length; i++)
            {
                ragdollBones[i].localPosition = Vector3.Lerp(savedBoneLocalPositions[i], targetBoneLocalPositions[i], smoothT);
                ragdollBones[i].localRotation = Quaternion.Slerp(savedBoneLocalRotations[i], targetBoneLocalRotations[i], smoothT);
            }

            if (cameraPivot != null)
            {
                cameraPivot.localPosition = Vector3.Lerp(cameraPivot.localPosition, defaultCameraLocalPos, Time.deltaTime * 10f);
            }

            blendElapsed += Time.deltaTime;
            if (t >= 1f)
            {
                isBlending = false;
                if (movement != null) movement.ResetVerticalVelocity();
                controller.enabled = true;
                movement.enabled = true;
            }
            return;
        }

        if (cameraPivot == null) return;

        if (isRagdoll)
        {
            Vector3 targetPos = hipsRigidbody.position + Vector3.up * 0.6f;
            cameraPivot.position = Vector3.Lerp(cameraPivot.position, targetPos, Time.deltaTime * 10f);
        }
        else
        {
            cameraPivot.localPosition = Vector3.Lerp(
                cameraPivot.localPosition,
                defaultCameraLocalPos,
                Time.deltaTime * 10f
            );
        }
    }
}
