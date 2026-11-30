using System;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Networking;

// Datos de perfil reutilizables por el lobby del FPS.
public static class AvatarProfile
{
    public const string PhotonKey = "avatarSeed";
    private const string LocalKey = "shooter.avatarSeed";

    public static string GetLocalSeed()
    {
        string seed = PlayerPrefs.GetString(LocalKey, "");
        if (string.IsNullOrWhiteSpace(seed))
            seed = ChangeLocalSeed();
        return seed;
    }

    public static string ChangeLocalSeed()
    {
        string seed = Guid.NewGuid().ToString("N");
        SetLocalSeed(seed);
        return seed;
    }

    public static void SetLocalSeed(string seed)
    {
        PlayerPrefs.SetString(LocalKey, seed);
        PlayerPrefs.Save();
        Publish(seed);
    }

    public static void PublishLocalSeed()
    {
        Publish(GetLocalSeed());
    }

    private static void Publish(string seed)
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null)
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { PhotonKey, seed } });
    }

    public static bool TryGetSeed(Player player, out string seed)
    {
        seed = null;
        if (player == null || !player.CustomProperties.TryGetValue(PhotonKey, out object value))
            return false;
        seed = value as string;
        return !string.IsNullOrWhiteSpace(seed);
    }

    public static string GetAvatarUrl(string seed)
    {
        return "https://api.dicebear.com/10.x/avataaars/png?seed=" + UnityWebRequest.EscapeURL(seed);
    }
}
