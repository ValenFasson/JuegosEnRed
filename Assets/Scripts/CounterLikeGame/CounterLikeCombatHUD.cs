using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

// El Canvas vive fuera de la jerarquia escalada del avatar y no captura clicks.
[RequireComponent(typeof(PhotonView))]
public sealed class CounterLikeCombatHUD : MonoBehaviourPun
{
    private PlayerHudView hud;

    private void Start()
    {
        if (PhotonNetwork.InRoom && (!photonView.IsMine ||
            photonView.OwnerActorNr != PhotonNetwork.LocalPlayer.ActorNumber))
            return;

        var root = new GameObject("Combat HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1; // debajo de pausa, chat y resultados
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        hud = root.AddComponent<PlayerHudView>();
        hud.Bind(gameObject);
    }

    private void OnEnable()
    {
        if (hud != null) hud.gameObject.SetActive(true);
    }

    private void OnDisable()
    {
        if (hud != null) hud.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (hud != null) Destroy(hud.gameObject);
    }
}
