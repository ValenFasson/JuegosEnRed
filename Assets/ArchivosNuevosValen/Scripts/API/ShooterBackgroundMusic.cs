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
    private double startTime;
    private float nextProposal;

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0.12f;
    }

    private void Update()
    {
        ShooterSceneFlow flow = ShooterSceneFlow.Active;
        bool playing = PhotonNetwork.InRoom && flow != null &&
            flow.Phase == MatchFlowPhase.InMatch &&
            SceneManager.GetActiveScene().name == flow.TargetScene;
        if (!playing)
        {
            if (source.isPlaying) source.Stop();
            if (loading != null) { StopCoroutine(loading); loading = null; }
            attempted = false;
            if (!PhotonNetwork.InRoom) selectedMatch = -1;
            return;
        }
        if (flow.MatchIndex != selectedMatch)
        {
            selectedMatch = flow.MatchIndex;
            selectedTrack = -1;
            if (loading != null) { StopCoroutine(loading); loading = null; }
            if (source.isPlaying) source.Stop();
            source.clip = null;
            if (downloadedClip != null) { Destroy(downloadedClip); downloadedClip = null; }
            attempted = false;
            nextProposal = 0f;
        }

        string trackKey = "music.track." + selectedMatch;
        string timeKey = "music.start." + selectedMatch;
        Hashtable room = PhotonNetwork.CurrentRoom.CustomProperties;
        if (!room.TryGetValue(trackKey, out object trackValue) || !(trackValue is int sharedTrack) ||
            sharedTrack < 0 || sharedTrack >= TrackTitles.Length || !room.TryGetValue(timeKey, out object timeValue))
        {
            if (PhotonNetwork.IsMasterClient && Time.realtimeSinceStartup >= nextProposal)
            {
                int previous = -1;
                if (room.TryGetValue("music.track." + (selectedMatch - 1), out object last) && last is int lastTrack &&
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
            if (loading != null) { StopCoroutine(loading); loading = null; }
            if (source.isPlaying) source.Stop();
            source.clip = null;
            if (downloadedClip != null) { Destroy(downloadedClip); downloadedClip = null; }
            attempted = false;
        }
        if (source.isPlaying || attempted) return;
        attempted = true;
        if (downloadedClip != null) PlayAtSharedTime();
        else loading = StartCoroutine(LoadMusic(TrackTitles[selectedTrack]));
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
    }
}
