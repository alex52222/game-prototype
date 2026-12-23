using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : NetworkBehaviour
{
    [SerializeField] private float speed = 5f;
    [SerializeField] private float gravity = -9.8f;
    [SerializeField] private float jumpHeight = 1.5f;
    [SerializeField] private float jumpBufferTime = 0.15f;

    private CharacterController controller;
    private float verticalVelocity;
    private float jumpBufferCounter;

    bool paused = GamePause.Instance != null &&
                  GamePause.Instance.IsPaused;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }


    private void Update()
    {
        if (!IsOwner || controller == null)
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

        if (!paused && controller.isGrounded && jumpBufferCounter > 0f)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpBufferCounter = 0f;
        }

        verticalVelocity += gravity * Time.deltaTime;

        float currentSpeed = speed;

        if (!paused && keyboard != null && keyboard.shiftKey.isPressed)
        {
            currentSpeed = speed * 2f;
        }

        Vector3 velocity = new Vector3(
            horizontalMove.x * currentSpeed,
            verticalVelocity,
            horizontalMove.z * currentSpeed
        );

        controller.Move(velocity * Time.deltaTime);
    }
}