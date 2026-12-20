using System;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.RemoteConfig;

public sealed class ShooterRemoteConfigService : MonoBehaviour
{
    private struct UserAttributes { }
    private struct AppAttributes { }

    [Header("Default Configuration")]
    [SerializeField] private bool mapRotationEnabled = true;
    [SerializeField] private string mapRotation = "FPS1,FPS2,FPS3";
    [SerializeField] private string defaultMap = "FPS1";

    public bool MapRotationEnabled => mapRotationEnabled;
    public string MapRotation => mapRotation;
    public string DefaultMap => defaultMap;

    private async void Start()
    {
        await RefreshAsync();
    }

    public async Task RefreshAsync()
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

            RuntimeConfig config = await RemoteConfigService.Instance.FetchConfigsAsync(new UserAttributes(), new AppAttributes());

            mapRotationEnabled = config.GetBool("MapRotationEnabled", mapRotationEnabled);
            mapRotation = config.GetString("MapRotation", mapRotation);
            defaultMap = config.GetString("DefaultMap", defaultMap);

            Debug.Log($"[LiveOps] Configuration origin: {config.origin}");
            Debug.Log($"[LiveOps] MapRotationEnabled: {mapRotationEnabled}");
            Debug.Log($"[LiveOps] MapRotation: {mapRotation}");
            Debug.Log($"[LiveOps] DefaultMap: {defaultMap}");
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LiveOps] Configuration error: {exception.Message}. Using available configuration.");
        }
    }
}