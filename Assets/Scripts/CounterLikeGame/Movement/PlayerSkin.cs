using ExitGames.Client.Photon;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Que skin usa cada jugador.
///
/// La skin es un numero: la posicion en la lista "skins" del prefab. Se guarda en las
/// Custom Properties del jugador de Photon, que son datos que Photon le manda solo a todos
/// (tambien a los que entran despues). Asi no hace falta ningun RPC.
///
/// Dos formas de elegirla:
/// - En el prefab, con "Selected Skin" (-1 = automatica segun el numero de jugador).
/// - Desde el menu, con PlayerSkin.Choose(numero), como hace SkinSelectManager. Le gana a la del prefab.
/// </summary>
[RequireComponent(typeof(PhotonView))]
public class PlayerSkin : MonoBehaviourPun
{
    public const string SkinKey = "skin";

    [Tooltip("Modelos posibles. Todos tienen que ser Humanoid. Tiene que ser la misma lista en todos los clientes.")]
    [SerializeField] private GameObject[] skins;
    [Tooltip("Nombre de cada skin, en el mismo orden que la lista de arriba.")]
    [SerializeField] private string[] skinNames;
    [Tooltip("Posicion en la lista de arriba. -1 = automatica segun el numero de jugador.")]
    [SerializeField] private int selectedSkin = -1;

    // Lo que se eligio en el menu. Es static para que sobreviva al cambio de escena.
    private static int menuSkin = -1;

    private int publishedSkin = -1;

    // Los usa la pantalla de seleccion (SkinSelectManager).
    public int SkinCount { get { return skins.Length; } }

    public GameObject GetSkin(int index)
    {
        return skins[Mathf.Clamp(index, 0, skins.Length - 1)];
    }

    public string GetSkinName(int index)
    {
        if (index < skinNames.Length)
            return skinNames[index];

        return skins[index].name; // si falta el nombre, el del modelo
    }

    private bool IsLocalPlayer
    {
        get { return !PhotonNetwork.InRoom || photonView.IsMine; }
    }

    /// <summary>Para el menu: elegir la skin antes de entrar a la partida (o durante).</summary>
    public static void Choose(int skinIndex)
    {
        menuSkin = skinIndex;
        Publish(skinIndex);
    }

    private void Update()
    {
        if (!IsLocalPlayer || !PhotonNetwork.InRoom)
            return;

        // Si cambio la skin elegida, se la avisamos a todos (una sola vez por cambio).
        int skin = GetSkinIndex();
        if (skin == publishedSkin)
            return;

        publishedSkin = skin;
        Publish(skin);
    }

    private static void Publish(int skin)
    {
        if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null)
            return;

        Hashtable properties = new Hashtable();
        properties.Add(SkinKey, skin);
        PhotonNetwork.LocalPlayer.SetCustomProperties(properties);
    }

    /// <summary>El numero de skin de este jugador.</summary>
    public int GetSkinIndex()
    {
        int skin = GetAutomaticSkin();

        if (IsLocalPlayer)
        {
            if (menuSkin >= 0)
                skin = menuSkin;
            else if (selectedSkin >= 0)
                skin = selectedSkin;
        }
        else if (photonView.Owner != null && photonView.Owner.CustomProperties.ContainsKey(SkinKey))
        {
            skin = (int)photonView.Owner.CustomProperties[SkinKey];
        }

        // Por si el numero es mas grande que la lista.
        return Mathf.Clamp(skin, 0, Mathf.Max(0, skins.Length - 1));
    }

    /// <summary>El modelo de la skin de este jugador.</summary>
    public GameObject GetSkinPrefab()
    {
        if (skins.Length == 0)
            return null;

        return skins[GetSkinIndex()];
    }

    // Jugador 1 = skin 0, jugador 2 = skin 1... y despues de la ultima vuelve a empezar.
    private int GetAutomaticSkin()
    {
        if (skins.Length == 0)
            return 0;

        int actorNumber = Mathf.Max(1, photonView.OwnerActorNr);
        return (actorNumber - 1) % skins.Length;
    }
}
