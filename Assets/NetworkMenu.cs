using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public class NetworkMenu : MonoBehaviour
{
    [SerializeField] private GameObject menuPanel;
    [SerializeField] private GameObject disconnectButton;

    private NetworkManager networkManager;
    private const ushort Port = 7777;

    private void Start()
    {
        networkManager = NetworkManager.Singleton;

        if (networkManager == null)
        {
            Debug.LogError("NetworkManager не найден в сцене!");
            return;
        }

        networkManager.OnClientConnectedCallback += OnConnected;
        networkManager.OnClientDisconnectCallback += OnDisconnected;

        if (disconnectButton != null)
            disconnectButton.SetActive(false);
    }

    public void StartHost()
    {
        UnityTransport transport = GetTransport();
        if (transport == null) return;

        transport.SetConnectionData("127.0.0.1", Port, "0.0.0.0");

        if (!networkManager.StartHost())
            Debug.LogError("Не удалось запустить Host.");
    }

    public void StartClient()
    {
        UnityTransport transport = GetTransport();
        if (transport == null) return;

        transport.SetConnectionData("127.0.0.1", Port);

        if (!networkManager.StartClient())
            Debug.LogError("Не удалось запустить Client.");
        else
            Debug.Log("Client запущен, ожидаем подключения...");
    }

    public void Disconnect()
    {
        if (networkManager != null && networkManager.IsListening)
        {
            networkManager.Shutdown();
        }

        ShowMenu();
    }

    private UnityTransport GetTransport()
    {
        if (networkManager == null)
        {
            Debug.LogError("NetworkManager не найден!");
            return null;
        }

        UnityTransport transport =
            networkManager.NetworkConfig.NetworkTransport as UnityTransport;

        if (transport == null)
            Debug.LogError("UnityTransport не найден!");

        return transport;
    }

    private void OnConnected(ulong clientId)
    {
        if (clientId != networkManager.LocalClientId)
            return;

        Debug.Log("Подключение установлено!");

        if (menuPanel != null)
            menuPanel.SetActive(false);

        if (disconnectButton != null)
            disconnectButton.SetActive(true);
    }

    private void OnDisconnected(ulong clientId)
    {
        if (clientId == networkManager.LocalClientId)
            ShowMenu();
    }

    private void ShowMenu()
    {
        if (menuPanel != null)
            menuPanel.SetActive(true);

        if (disconnectButton != null)
            disconnectButton.SetActive(false);
    }

    private void OnDestroy()
    {
        if (networkManager == null) return;

        networkManager.OnClientConnectedCallback -= OnConnected;
        networkManager.OnClientDisconnectCallback -= OnDisconnected;
    }
}