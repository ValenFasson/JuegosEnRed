using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using Photon.Pun;

// Prueba independiente: DiceBear genera un PNG distinto para cada seed.
public sealed class AvatarApiPreview : MonoBehaviourPunCallbacks
{
    private Texture2D avatar;
    private string status = "Genera una imagen para tu perfil de jugador.";
    private bool loading;
    private Vector2 scrollPosition;

    private void Start()
    {
        StartCoroutine(DownloadAvatar(AvatarProfile.GetLocalSeed()));
        AvatarProfile.PublishLocalSeed();
    }

    private void GenerateAvatar()
    {
        if (!loading)
            StartCoroutine(DownloadAvatar(AvatarProfile.ChangeLocalSeed()));
    }

    private IEnumerator DownloadAvatar(string seed)
    {
        loading = true;
        status = "Cargando avatar...";
        string url = AvatarProfile.GetAvatarUrl(seed);

        using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(url))
        {
            request.timeout = 15;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                status = "No se pudo cargar. Revisa tu conexion e intenta otra vez.";
                Debug.LogWarning("Error al obtener avatar: " + request.error);
            }
            else
            {
                Texture2D previous = avatar;
                avatar = DownloadHandlerTexture.GetContent(request);
                if (previous != null)
                    Destroy(previous);
                status = "Imagen de jugador generada con DiceBear.";
            }
        }
        loading = false;
    }

    private void OnGUI()
    {
        float width = Mathf.Max(1f, Mathf.Min(440f, Screen.width - 24f));
        float height = Mathf.Max(1f, Screen.height - 24f);
        float imageSize = Mathf.Max(1f, Mathf.Min(200f, width - 48f));

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 22,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true
        };
        GUIStyle textStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true
        };

        GUILayout.BeginArea(new Rect((Screen.width - width) / 2f, 12f, width, height), GUI.skin.box);
        scrollPosition = GUILayout.BeginScrollView(scrollPosition);
        GUILayout.Space(18f);
        GUILayout.Label("FPS · FOTO DE JUGADOR", titleStyle);
        GUILayout.Space(6f);
        GUILayout.Label("Prueba de perfil para el segundo parcial", textStyle);
        GUILayout.Space(18f);
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        Rect image = GUILayoutUtility.GetRect(imageSize, imageSize, GUILayout.Width(imageSize), GUILayout.Height(imageSize));
        if (avatar != null)
            GUI.DrawTexture(image, avatar, ScaleMode.ScaleToFit);
        else
            GUI.Box(image, loading ? "Cargando..." : "Sin imagen");
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.Space(16f);
        GUILayout.Label(status, textStyle, GUILayout.MinHeight(42f));
        GUILayout.Space(10f);
        GUI.enabled = !loading;
        if (GUILayout.Button("Cambiar imagen de jugador", GUILayout.Height(44f)))
            GenerateAvatar();
        GUI.enabled = true;
        GUILayout.Space(18f);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    public override void OnJoinedRoom()
    {
        AvatarProfile.PublishLocalSeed();
    }

    private void OnDestroy()
    {
        if (avatar != null)
            Destroy(avatar);
    }
}
