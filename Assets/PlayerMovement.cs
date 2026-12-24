using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : NetworkBehaviour
{
    private static readonly List<PlayerMovement> ActivePlayers = new List<PlayerMovement>();

    [SerializeField] private float speed = 5f;
    [SerializeField] private float gravity = -12f;
    [SerializeField] private float jumpHeight = 1.8f;
    [SerializeField] private float jumpBufferTime = 0.15f;
    [SerializeField] private Animator animator;
    [SerializeField] private ClientNetworkAnimator clientNetworkAnimator;

    [Header("Защита от спауна друг в друге")]
    [SerializeField] private float separationRadius = 0.88f;
    [SerializeField] private float separationPushSpeed = 4.5f;

    private CharacterController controller;
    private float verticalVelocity;
    private float jumpBufferCounter;
    private Vector3 separationVelocity;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (clientNetworkAnimator == null)
        {
            clientNetworkAnimator = GetComponent<ClientNetworkAnimator>();
        }
    }

    private void OnEnable()
    {
        if (!ActivePlayers.Contains(this))
            ActivePlayers.Add(this);
    }

    private void OnDisable()
    {
        ActivePlayers.Remove(this);
    }

    public void ResetVerticalVelocity()
    {
        verticalVelocity = 0f;
        jumpBufferCounter = 0f;
        separationVelocity = Vector3.zero;
    }

    private Vector3 ComputeOverlapPush()
    {
        Vector3 push = Vector3.zero;
        Vector3 myPos = transform.position;

        for (int i = 0; i < ActivePlayers.Count; i++)
        {
            PlayerMovement other = ActivePlayers[i];
            if (other == null || other == this) continue;
            if (other.controller == null || !other.controller.enabled) continue;

            Vector3 otherPos = other.transform.position;
            if (Mathf.Abs(myPos.y - otherPos.y) > 1.8f) continue;

            Vector3 delta = myPos - otherPos;
            delta.y = 0f;
            float dist = delta.magnitude;
            if (dist >= separationRadius) continue;

            Vector3 dir;
            if (dist < 0.02f)
            {
                // Если заспавнились в одной точке — разводим в разные стороны по ID игрока
                dir = GetDeterministicPushDirection(OwnerClientId);
            }
            else
            {
                dir = delta / dist;
            }

            float strength = Mathf.Clamp01((separationRadius - dist) / separationRadius);
            push += dir * Mathf.Lerp(1.8f, separationPushSpeed, strength);
        }

        return Vector3.ClampMagnitude(push, separationPushSpeed);
    }

    private static Vector3 GetDeterministicPushDirection(ulong clientId)
    {
        // Направления в основном в +X / -Z (вглубь стартовой площадки), но уникальные для каждого клиента
        switch (clientId % 4)
        {
            case 0: return new Vector3(1f, 0f, 0f);
            case 1: return new Vector3(0f, 0f, -1f);
            case 2: return new Vector3(0.707f, 0f, -0.707f);
            default: return new Vector3(0.707f, 0f, 0.707f);
        }
    }

    private void Update()
    {
        if (!IsOwner || controller == null || !controller.enabled)
            return;

        bool paused = GamePause.Instance != null &&
                      GamePause.Instance.IsPaused;

        Keyboard keyboard = Keyboard.current;

        float moveX = 0f;
        float moveZ = 0f;

        if (!paused)
        {
            if (keyboard != null)
            {
                if (keyboard.spaceKey.wasPressedThisFrame)
                    jumpBufferCounter = jumpBufferTime;
                else
                    jumpBufferCounter -= Time.deltaTime;

                if (keyboard.rKey.wasPressedThisFrame && clientNetworkAnimator != null)
                    clientNetworkAnimator.SetTrigger("Wave");

                if (keyboard.dKey.isPressed) moveX += 1f;
                if (keyboard.aKey.isPressed) moveX -= 1f;
                if (keyboard.wKey.isPressed) moveZ += 1f;
                if (keyboard.sKey.isPressed) moveZ -= 1f;
            }
            else
            {
                jumpBufferCounter = 0f;
            }
        }
        else
        {
            jumpBufferCounter = 0f;
        }

        Vector3 horizontalMove =
            (transform.right * moveX + transform.forward * moveZ).normalized;

        if (controller.isGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }

        if (!paused && controller.isGrounded && jumpBufferCounter > 0f) // jump
        {
            if (clientNetworkAnimator != null)
                clientNetworkAnimator.SetTrigger("Jump");
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpBufferCounter = 0f;
        }

        verticalVelocity += gravity * Time.deltaTime;

        float currentSpeed = speed;

        if (!paused && keyboard != null && keyboard.shiftKey.isPressed)
        {
            currentSpeed = speed * 2f;
        }

        // Если игроки пересекаются (например, заспавнились друг в друге), мягко раздвигаем их в стороны
        Vector3 overlapPush = ComputeOverlapPush();
        if (overlapPush.sqrMagnitude > 0.01f)
        {
            separationVelocity = overlapPush;
        }
        else
        {
            separationVelocity = Vector3.MoveTowards(separationVelocity, Vector3.zero, 14f * Time.deltaTime);
        }

        Vector3 velocity = new Vector3(
            horizontalMove.x * currentSpeed + separationVelocity.x,
            verticalVelocity,
            horizontalMove.z * currentSpeed + separationVelocity.z
        );

        controller.Move(velocity * Time.deltaTime);
        if (animator != null)
            animator.SetFloat("Speed", horizontalMove.magnitude * currentSpeed);
    }
}
