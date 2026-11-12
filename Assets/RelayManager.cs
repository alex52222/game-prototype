
using System;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

public class RelayManager : MonoBehaviour
{
    private string joinCode = "";
    private string joinCodeInput = "";
    private string status = "Not connected";

    private bool busy = false;

    private const int MaxConnections = 7;
    private const string ConnectionType = "dtls";

    private async Task InitializeServices()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            await UnityServices.InitializeAsync();
        }

        if (!AuthenticationService.Instance.IsSignedIn)
        {
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        Debug.Log("Player ID: " + AuthenticationService.Instance.PlayerId);
    }

    private async void CreateRelay()
    {
        busy = true;
        status = "Creating Relay...";

        try
        {
            await InitializeServices();

            Allocation allocation =
                await RelayService.Instance.CreateAllocationAsync(MaxConnections);

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();

            transport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(allocation, ConnectionType)
            );

            joinCode = await RelayService.Instance.GetJoinCodeAsync(
                allocation.AllocationId
            );

            bool started = NetworkManager.Singleton.StartHost();

            status = started
                ? "Host started!"
                : "Failed to start Host";

            Debug.Log("Relay Join Code: " + joinCode);
        }
        catch (Exception e)
        {
            status = "Error: " + e.Message;
            Debug.LogException(e);
        }
        finally
        {
            busy = false;
        }
    }

    private async void JoinRelay()
    {
        busy = true;
        status = "Joining Relay...";

        try
        {
            await InitializeServices();

            JoinAllocation allocation =
                await RelayService.Instance.JoinAllocationAsync(
                    joinCodeInput.Trim()
                );

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();

            transport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(allocation, ConnectionType)
            );

            bool started = NetworkManager.Singleton.StartClient();

            status = started
                ? "Connecting to Host..."
                : "Failed to start Client";
        }
        catch (Exception e)
        {
            status = "Error: " + e.Message;
            Debug.LogException(e);
        }
        finally
        {
            busy = false;
        }
    }

    private void Disconnect()
    {
        NetworkManager.Singleton.Shutdown();
        joinCode = "";
        status = "Disconnected";
    }

    private void OnGUI()
    {
        GUILayout.BeginArea(
            new Rect(20, 20, 320, 280),
            GUI.skin.box
        );

        GUILayout.Label("MULTIPLAYER PROTOTYPE");
        GUILayout.Space(10);

        GUILayout.Label("Status: " + status);

        GUILayout.Space(10);

        bool networkRunning =
            NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsListening;
        

        GUI.enabled = !busy && !networkRunning;

        if (GUILayout.Button("CREATE HOST", GUILayout.Height(35)))
        {
            CreateRelay();
        }

        GUILayout.Space(10);

        GUILayout.Label("Your Join Code: " + joinCode);

        GUILayout.Space(10);

        joinCodeInput = GUILayout.TextField(joinCodeInput);

        if (GUILayout.Button("JOIN GAME", GUILayout.Height(35)))
        {
            if (!string.IsNullOrWhiteSpace(joinCodeInput))
            {
                JoinRelay();
            }
            else
            {
                status = "Enter a Join Code";
            }
        }

        GUI.enabled = !busy;

        if (GUILayout.Button("DISCONNECT", GUILayout.Height(30)))
        {
            Disconnect();
        }

        GUI.enabled = true;

        GUILayout.EndArea();
    }
}
