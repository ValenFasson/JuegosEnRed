using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

// Prueba educativa con la API publica de Audius.
public sealed class MusicApiPreview : MonoBehaviour
{
    [Serializable] private class ApiResponse { public Track[] data; }
    [Serializable] private class Artist { public string name; }
    [Serializable] private class Track
    {
        public string id;
        public string title;
        public string license;
        public string permalink;
        public bool is_streamable;
        public Artist user;
    }

    private AudioSource player;
    private AudioClip currentClip;
    private string status = "Busca una cancion para comenzar.";
    private string trackInfo = "";
    private string trackUrl = "";
    private bool loading;
    private Vector2 scroll;

    private void Awake()
    {
        if (Camera.main == null)
        {
            GameObject background = new GameObject("Demo Camera");
            Camera camera = background.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.08f, 0.1f, 0.14f);
        }
        player = gameObject.AddComponent<AudioSource>();
        player.playOnAwake = false;
        player.loop = false;
        gameObject.AddComponent<AudioListener>();
    }

    private IEnumerator FindTrack()
    {
        loading = true;
        status = "Buscando musica en Audius...";
        string[] searches = { "battle instrumental", "action soundtrack", "combat music" };
        string search = searches[UnityEngine.Random.Range(0, searches.Length)];
        string url = "https://api.audius.co/v1/tracks/search?query=" + UnityWebRequest.EscapeURL(search) + "&limit=20";
        Track track = null;

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 15;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                status = "No se pudo consultar Audius: " + request.error;
                loading = false;
                yield break;
            }

            ApiResponse response = null;
            try { response = JsonUtility.FromJson<ApiResponse>(request.downloadHandler.text); }
            catch (Exception exception) { Debug.LogWarning("Respuesta invalida: " + exception.Message); }
            if (response == null || response.data == null || response.data.Length == 0)
            {
                status = "La API no devolvio una cancion reproducible. Intenta otra vez.";
                loading = false;
                yield break;
            }
            int start = UnityEngine.Random.Range(0, response.data.Length);
            for (int i = 0; i < response.data.Length; i++)
            {
                Track candidate = response.data[(start + i) % response.data.Length];
                if (candidate != null && candidate.is_streamable && !string.IsNullOrEmpty(candidate.id))
                {
                    track = candidate;
                    break;
                }
            }
            if (track == null)
            {
                status = "No se encontraron canciones disponibles para reproducir.";
                loading = false;
                yield break;
            }
        }

        status = "Descargando audio...";
        string audioUrl = "https://api.audius.co/v1/tracks/" + UnityWebRequest.EscapeURL(track.id) + "/stream";
        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(audioUrl, AudioType.MPEG))
        {
            request.timeout = 30;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                status = "No se pudo cargar el audio: " + request.error;
                loading = false;
                yield break;
            }
            AudioClip next = DownloadHandlerAudioClip.GetContent(request);
            if (next == null)
            {
                status = "Unity no pudo leer el audio recibido.";
                loading = false;
                yield break;
            }
            player.Stop();
            player.clip = next;
            if (currentClip != null) Destroy(currentClip);
            currentClip = next;
            trackInfo = track.title + "\n" + (track.user != null ? track.user.name : "Artista desconocido") + "\nLicencia: " + (string.IsNullOrEmpty(track.license) ? "Consultar al artista" : track.license);
            trackUrl = string.IsNullOrEmpty(track.permalink) ? "" : "https://audius.co" + track.permalink;
            player.Play();
            status = "Reproduciendo";
        }
        loading = false;
    }

    private void OnGUI()
    {
        float width = Mathf.Max(1f, Mathf.Min(440f, Screen.width - 24f));
        float height = Mathf.Max(1f, Screen.height - 24f);
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        GUIStyle text = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        GUILayout.BeginArea(new Rect((Screen.width - width) / 2f, 12f, width, height), GUI.skin.box);
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.Space(20f);
        GUILayout.Label("FPS · PRUEBA DE MUSICA", title);
        GUILayout.Space(12f);
        GUILayout.Label("Consulta de canciones con la API de Audius", text);
        GUILayout.Space(25f);
        GUILayout.Label(status, text, GUILayout.MinHeight(40f));
        GUILayout.Label(trackInfo, text, GUILayout.MinHeight(45f));
        GUILayout.Space(10f);
        GUI.enabled = !loading;
        if (GUILayout.Button("Buscar otra cancion", GUILayout.Height(45f))) StartCoroutine(FindTrack());
        GUI.enabled = currentClip != null;
        if (GUILayout.Button(player.isPlaying ? "Pausar" : "Reproducir", GUILayout.Height(40f)))
        {
            if (player.isPlaying) { player.Pause(); status = "Pausado"; }
            else { player.UnPause(); if (!player.isPlaying) player.Play(); status = "Reproduciendo"; }
        }
        GUI.enabled = !string.IsNullOrEmpty(trackUrl);
        if (GUILayout.Button("Ver cancion en Audius", GUILayout.Height(40f))) Application.OpenURL(trackUrl);
        GUI.enabled = true;
        GUILayout.Space(15f);
        GUILayout.Label("Uso de prueba. Revisa la licencia antes de usar una cancion en el juego.", text);
        GUILayout.Space(15f);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void OnDestroy()
    {
        if (player != null) player.Stop();
        if (currentClip != null) Destroy(currentClip);
    }
}
