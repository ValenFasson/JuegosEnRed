using System;
using System.Collections;
using Photon.Pun;
using Shooter.Flow;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// El Master comparte la pista y el reloj; cada cliente la descarga desde Wikimedia.
public sealed class ShooterBackgroundMusic : MonoBehaviour
{
    private const string VolumePreferenceKey = "shooter.music.volume";
    private const float DefaultMusicVolume = 0.12f;
    private enum MusicContext { None, Lobby, Match }

    [Serializable] private sealed class Response { public Query query; }
    [Serializable] private sealed class Query { public Page[] pages; }
    [Serializable] private sealed class Page { public ImageInfo[] imageinfo; }
    [Serializable] private sealed class ImageInfo { public string url; }

    private const string ApiUrl = "https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&prop=imageinfo&iiprop=url&titles=";
    private static readonly string[] TrackTitles =
    {
        "File:Komiku - 17 - Action Fight.ogg",
        "File:Komiku - 02 - Action Time Attack Research.ogg",
        "File:GameBGM.ogg"
    };
    private AudioSource source;
    private AudioClip downloadedClip;
    private Coroutine loading;
    private bool attempted;
    private int selectedTrack = -1;
    private int selectedMatch = -1;
    private MusicContext activeContext;
    private double startTime;
    private float nextProposal;

    public static ShooterBackgroundMusic Instance { get; private set; }
    public static float UserVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePreferenceKey, 1f));

    public static void SetUserVolume(float volume)
    {
        PlayerPrefs.SetFloat(VolumePreferenceKey, Mathf.Clamp01(volume));
        if (Instance != null)
            Instance.ApplyVolume();
    }

    private void Awake()
    {
        Instance = this;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        ApplyVolume();
    }

    private void ApplyVolume()
    {
        if (source != null)
            source.volume = DefaultMusicVolume * UserVolume;
    }

    private void Update()
    {
        ShooterSceneFlow flow = ShooterSceneFlow.Active;
        bool inTargetScene = flow != null &&
            SceneManager.GetActiveScene().name == flow.TargetScene;
        MusicContext context = !PhotonNetwork.InRoom || !inTargetScene
            ? MusicContext.None
            : flow.IsLobbyActive
                ? MusicContext.Lobby
                : flow.Phase == MatchFlowPhase.InMatch
                    ? MusicContext.Match
                    : MusicContext.None;

        if (context == MusicContext.None)
        {
            if (activeContext != MusicContext.None)
            {
                ResetTrack();
                activeContext = MusicContext.None;
                selectedMatch = -1;
            }
            return;
        }

        int matchIndex = context == MusicContext.Match ? flow.MatchIndex : -1;
        if (context != activeContext || matchIndex != selectedMatch)
        {
            ResetTrack();
            activeContext = context;
            selectedMatch = matchIndex;
            nextProposal = 0f;
        }

        string trackKey = context == MusicContext.Lobby
            ? "music.lobby.track"
            : "music.track." + selectedMatch;
        string timeKey = context == MusicContext.Lobby
            ? "music.lobby.start"
            : "music.start." + selectedMatch;
        Hashtable room = PhotonNetwork.CurrentRoom.CustomProperties;
        if (!room.TryGetValue(trackKey, out object trackValue) || !(trackValue is int sharedTrack) ||
            sharedTrack < 0 || sharedTrack >= TrackTitles.Length || !room.TryGetValue(timeKey, out object timeValue))
        {
            if (PhotonNetwork.IsMasterClient && Time.realtimeSinceStartup >= nextProposal)
            {
                int previous = -1;
                string previousKey = context == MusicContext.Lobby
                    ? "music.track." + flow.MatchIndex
                    : selectedMatch == 0
                        ? "music.lobby.track"
                        : "music.track." + (selectedMatch - 1);
                if (room.TryGetValue(previousKey, out object last) && last is int lastTrack &&
                    lastTrack >= 0 && lastTrack < TrackTitles.Length) previous = lastTrack;
                int choice = previous < 0 ? UnityEngine.Random.Range(0, TrackTitles.Length) : UnityEngine.Random.Range(0, TrackTitles.Length - 1);
                if (previous >= 0 && choice >= previous) choice++;
                PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { trackKey, choice }, { timeKey, PhotonNetwork.Time } });
                nextProposal = Time.realtimeSinceStartup + 3f;
            }
            return;
        }
        if (!(timeValue is double sharedStart)) return;
        startTime = sharedStart;
        if (selectedTrack != sharedTrack)
        {
            selectedTrack = sharedTrack;
            ResetTrack();
            selectedTrack = sharedTrack;
        }
        if (source.isPlaying || attempted) return;
        attempted = true;
        if (downloadedClip != null) PlayAtSharedTime();
        else loading = StartCoroutine(LoadMusic(TrackTitles[selectedTrack]));
    }

    private void ResetTrack()
    {
        if (loading != null) { StopCoroutine(loading); loading = null; }
        if (source.isPlaying) source.Stop();
        source.clip = null;
        if (downloadedClip != null) { Destroy(downloadedClip); downloadedClip = null; }
        selectedTrack = -1;
        attempted = false;
    }

    private IEnumerator LoadMusic(string title)
    {
        string audioUrl = null;
        using (UnityWebRequest request = UnityWebRequest.Get(ApiUrl + UnityWebRequest.EscapeURL(title)))
        {
            request.timeout = 15;
            request.SetRequestHeader("User-Agent", "JuegosEnRedStudentDemo/1.0 (Unity educational project)");
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
                Debug.LogWarning("Musica: error consultando Wikimedia: " + request.error);
            else
            {
                try
                {
                    Response response = JsonUtility.FromJson<Response>(request.downloadHandler.text);
                    if (response?.query?.pages != null && response.query.pages.Length > 0 &&
                        response.query.pages[0].imageinfo != null && response.query.pages[0].imageinfo.Length > 0)
                        audioUrl = response.query.pages[0].imageinfo[0].url;
                }
                catch (Exception error) { Debug.LogWarning("Musica: respuesta invalida: " + error.Message); }
            }
        }
        if (string.IsNullOrEmpty(audioUrl))
        {
            Debug.LogWarning("Musica: la API no devolvio la direccion del audio.");
            loading = null;
            yield break;
        }
        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(audioUrl, AudioType.OGGVORBIS))
        {
            request.timeout = 30;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
                Debug.LogWarning("Musica: error descargando el audio: " + request.error);
            else
            {
                downloadedClip = DownloadHandlerAudioClip.GetContent(request);
                if (downloadedClip != null)
                {
                    source.clip = downloadedClip;
                    PlayAtSharedTime();
                }
            }
        }
        loading = null;
    }

    private void PlayAtSharedTime()
    {
        if (downloadedClip == null || downloadedClip.length <= 0f) return;
        // Cada cliente avanza segun el reloj de Photon, incluido quien llega tarde.
        double elapsed = Math.Max(0d, PhotonNetwork.Time - startTime);
        source.time = (float)(elapsed % downloadedClip.length);
        source.Play();
    }

    private void OnDestroy()
    {
        if (source != null) source.Stop();
        if (downloadedClip != null) Destroy(downloadedClip);
        if (Instance == this) Instance = null;
    }
}
