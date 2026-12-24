using System;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;

public class PlayerLook : NetworkBehaviour
{
    [SerializeField] private Transform cameraPivot;
    [SerializeField] private float mouseSensitivity = 0.1f;
    [SerializeField] private Transform headBone;
    [SerializeField] private Transform neckBone;

    private float verticalRotation;

    public override void OnNetworkSpawn()
    {
        if (!IsOwner)
        {
            Camera playerCamera = cameraPivot.GetComponentInChildren<Camera>();

            if (playerCamera != null)
            {
                playerCamera.enabled = false;

                AudioListener listener = playerCamera.GetComponent<AudioListener>();

                if (listener != null)
                    listener.enabled = false;
            }

            enabled = false;
            return;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        if (!IsOwner)
            return;

        if (Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (GamePause.Instance != null)
            {
                GamePause.Instance.TogglePause();

                Cursor.lockState = GamePause.Instance.IsPaused
                    ? CursorLockMode.None
                    : CursorLockMode.Locked;

                Cursor.visible = GamePause.Instance.IsPaused;
            }
        }

        if (GamePause.Instance != null && GamePause.Instance.IsPaused)
            return;

        if (Mouse.current == null)
            return;

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        float mouseX = mouseDelta.x * mouseSensitivity;
        float mouseY = mouseDelta.y * mouseSensitivity;

        transform.Rotate(Vector3.up * mouseX);

        verticalRotation -= mouseY;
        verticalRotation = Mathf.Clamp(verticalRotation, -85f, 85f);

        cameraPivot.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
    }

    private void LateUpdate()
    {
        if (IsOwner && headBone !=null && neckBone !=null)
        {
            headBone.localScale = Vector3.zero;
            neckBone.localScale = Vector3.zero;
        }
    }

    private void OnDisable()
    {
        if (IsOwner)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
    
}
