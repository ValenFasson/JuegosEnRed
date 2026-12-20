using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class MapRotationService : MonoBehaviour
{
    [SerializeField] private ShooterRemoteConfigService remoteConfig;
    [SerializeField] private string[] availableMaps = { "FPS1", "FPS2", "FPS3" };

    public string GetMap(int matchIndex)
    {
        string fallbackMap = GetDefaultMap();

        if (!remoteConfig.MapRotationEnabled)
        {
            return fallbackMap;
        }

        List<string> rotation = GetValidRotation();

        if (rotation.Count == 0)
        {
            return fallbackMap;
        }

        int index = Math.Max(0, matchIndex) % rotation.Count;

        return rotation[index];
    }

    private List<string> GetValidRotation()
    {
        List<string> rotation = new();

        foreach (string value in remoteConfig.MapRotation.Split(','))
        {
            string map = value.Trim();

            if (IsValidMap(map) && !rotation.Contains(map))
            {
                rotation.Add(map);
            }
        }

        return rotation;
    }

    private string GetDefaultMap()
    {
        string defaultMap = remoteConfig.DefaultMap.Trim();

        if (IsValidMap(defaultMap))
        {
            return defaultMap;
        }

        foreach (string map in availableMaps)
        {
            if (!string.IsNullOrWhiteSpace(map))
            {
                return map;
            }
        }

        throw new InvalidOperationException("No available maps configured.");
    }

    private bool IsValidMap(string map)
    {
        return !string.IsNullOrWhiteSpace(map) && Array.IndexOf(availableMaps, map) >= 0;
    }

    [ContextMenu("Test Map Rotation")]
    private async void TestMapRotation()
    {
        await remoteConfig.RefreshAsync();

        for (int i = 0; i < 6; i++)
        {
            Debug.Log($"[LiveOps] Match {i + 1}: {GetMap(i)}");
        }
    }
}