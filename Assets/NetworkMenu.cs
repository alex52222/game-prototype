using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using TMPro;

public class NetworkMenu : MonoBehaviour
{
    [SerializeField] private TMP_InputField addressInput;

    private ushort port = 7777;

    public void StartHost()
    {
        UnityTransport transport =
            NetworkManager.Singleton.NetworkConfig.NetworkTransport
                as UnityTransport;

        if (transport == null)
        {
            Debug.LogError("Unity Transport не найден!");
            return;
        }

        transport.SetConnectionData(
            "127.0.0.1",
            port,
            "0.0.0.0"
        );

        NetworkManager.Singleton.StartHost();
    }

    public void StartClient()
    {
        UnityTransport transport =
            NetworkManager.Singleton.NetworkConfig.NetworkTransport
                as UnityTransport;

        if (transport == null)
        {
            Debug.LogError("Unity Transport не найден!");
            return;
        }

        string address = addressInput.text.Trim();

        if (string.IsNullOrEmpty(address))
        {
            address = "127.0.0.1";
        }

        transport.SetConnectionData(address, port);

        NetworkManager.Singleton.StartClient();
    }

    public void Disconnect()
    {
        if (NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsListening)
        {
            NetworkManager.Singleton.Shutdown();
        }
    }
}