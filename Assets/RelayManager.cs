using System;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;

public class RelayManager : MonoBehaviour
{
    private const uint TargetTickRate = 60;

    // переменные
    private Allocation _relay;
    private string _joincode;
    private JoinAllocation _joinAllocation;
    private string _inputJoinCode = "";
    private bool _isConnecting = false;
    private string _statusMessage = "";
    private bool _menuVisible = true;
    private Task _initTask;

    // Инициализация Unity Services
    private async void Start()
    {
        ApplyTickRate();
        await EnsureServicesInitializedAsync();
    }

    private static void ApplyTickRate()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && !nm.IsListening && nm.NetworkConfig != null)
        {
            nm.NetworkConfig.TickRate = TargetTickRate;
        }
    }

    private Task EnsureServicesInitializedAsync()
    {
        if (UnityServices.State == ServicesInitializationState.Initialized &&
            AuthenticationService.Instance.IsSignedIn)
        {
            return Task.CompletedTask;
        }

        if (_initTask == null || _initTask.IsCompleted)
        {
            _initTask = InitializeServicesAsync();
        }

        return _initTask;
    }

    private async Task InitializeServicesAsync()
    {
        try
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                await UnityServices.InitializeAsync();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }

            Debug.Log("Player ID:" + AuthenticationService.Instance.PlayerId);
        }
        catch (Exception e)
        {
            _statusMessage = "Ошибка инициализации Unity Services.";
            Debug.LogException(e);
            throw;
        }
    }

    // Создание Relay
    private async Task RelayCreate()
    {
        _relay = await RelayService.Instance.CreateAllocationAsync(7);
    }

    // Получение Join Code
    private async Task GetJoinCode()
    {
        _joincode = await RelayService.Instance.GetJoinCodeAsync(_relay.AllocationId);
    }

    private void ConfigureTransport()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        ApplyTickRate();
        var transport = networkManager.GetComponent<UnityTransport>();
        var preobrazovatel = AllocationUtils.ToRelayServerData(_relay, "dtls");
        transport.SetRelayServerData(preobrazovatel);
    }

    private async Task CreateHost()
    {
        try
        {
            if (NetworkManager.Singleton == null)
                return;

            if (NetworkManager.Singleton.IsListening || _isConnecting)
            {
                Debug.Log("Уже подключены или запущен хост");
                return;
            }

            _isConnecting = true;
            _statusMessage = "Создаём комнату...";
            await EnsureServicesInitializedAsync();
            await RelayCreate();
            await GetJoinCode();
            Debug.Log("Join Code: " + _joincode);
            ConfigureTransport();
            NetworkManager.Singleton.StartHost();
            _statusMessage = "";
            _menuVisible = false;
        }
        catch (Exception e)
        {
            _statusMessage = "Не удалось создать хост. Проверь интернет.";
            Debug.LogException(e);
        }
        finally
        {
            _isConnecting = false;
        }
    }

    private void OnGUI()
    {
        if (!_menuVisible)
            return;
        if (GUI.Button(new Rect(20, 20, 150, 40), "Create Host"))
        {
            _ = CreateHost();
        }
        _inputJoinCode = GUI.TextField(
            new Rect(20, 100, 150, 30),
            _inputJoinCode);
        if (GUI.Button(new Rect(20, 140, 150, 40), "Join Game"))
        {
            _ = JoinGame(_inputJoinCode);
        }
        if (GUI.Button(new Rect(20, 190, 150, 40), "Disconnect"))
        {
            Disconnect();
        }
        GUI.Label(new Rect(20, 280, 300, 30), "Room Code: " + _joincode);
        GUI.Label(new Rect(20, 240, 300, 60), _statusMessage);
    }

    private async Task JoinRelay(string joinCode)
    {
        _joinAllocation = await RelayService.Instance.JoinAllocationAsync(joinCode);
    }

    private void ConfigureClientTransport()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        ApplyTickRate();
        var transport = networkManager.GetComponent<UnityTransport>();
        var preobrazovatel = AllocationUtils.ToRelayServerData(_joinAllocation, "dtls");
        transport.SetRelayServerData(preobrazovatel);
    }

    private async Task JoinGame(string joinCode)
    {
        try
        {
            if (NetworkManager.Singleton == null)
                return;

            if (NetworkManager.Singleton.IsListening || _isConnecting)
            {
                Debug.Log("Уже подключены или запущен хост");
                return;
            }

            joinCode = joinCode != null ? joinCode.Trim() : "";
            if (string.IsNullOrEmpty(joinCode))
            {
                _statusMessage = "Введи код комнаты.";
                return;
            }

            _isConnecting = true;
            _statusMessage = "Подключаемся...";
            await EnsureServicesInitializedAsync();
            await JoinRelay(joinCode);
            ConfigureClientTransport();
            NetworkManager.Singleton.StartClient();
            _statusMessage = "";
            _menuVisible = false;
        }
        catch (Exception e)
        {
            _statusMessage = "Не удалось подключиться. Проверь код и интернет.";
            _inputJoinCode = "";
            Debug.LogException(e);
        }
        finally
        {
            _isConnecting = false;
        }
    }

    // Отключение
    private void Disconnect()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.Shutdown();
        }
        _statusMessage = "";
        _menuVisible = true;
    }

    private void Update()
    {
        if (NetworkManager.Singleton == null)
            return;

        if (!NetworkManager.Singleton.IsListening)
        {
            _menuVisible = true;
            return;
        }

        if (GamePause.Instance != null)
        {
            _menuVisible = GamePause.Instance.IsPaused;
        }
    }
}
