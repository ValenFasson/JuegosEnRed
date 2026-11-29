using Photon.Pun;
using UnityEngine;

/// <summary>Small local-only HUD for checking health, ammunition, and death in the combat test.</summary>
[RequireComponent(typeof(PhotonView))]
public sealed class CounterLikeCombatHUD : MonoBehaviourPun
{
    [SerializeField] private Vector2 panelPosition = new Vector2(18f, 18f);
    [SerializeField] private float panelWidth = 260f;

    private PlayerHealth health;
    private PlayerWeaponController weapon;

    private bool IsLocalPlayer => !PhotonNetwork.InRoom || photonView.IsMine;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        weapon = GetComponent<PlayerWeaponController>();
    }

    private void OnGUI()
    {
        if (!IsLocalPlayer)
            return;

        float y = Screen.height - panelPosition.y - 76f;
        GUI.Box(new Rect(panelPosition.x, y, panelWidth, 68f), GUIContent.none);

        float currentHealth = health != null ? health.CurrentHealth : 0f;
        float maximumHealth = health != null ? health.MaximumHealth : 100f;
        float healthRatio = maximumHealth > 0f ? Mathf.Clamp01(currentHealth / maximumHealth) : 0f;

        GUI.Label(new Rect(panelPosition.x + 10f, y + 5f, panelWidth - 20f, 20f),
            $"VIDA  {Mathf.CeilToInt(currentHealth)} / {Mathf.CeilToInt(maximumHealth)}");

        Color oldColor = GUI.color;
        GUI.color = healthRatio > 0.5f ? new Color(0.2f, 0.85f, 0.25f) : new Color(0.95f, 0.25f, 0.2f);
        GUI.Box(new Rect(panelPosition.x + 10f, y + 27f, (panelWidth - 20f) * healthRatio, 8f), GUIContent.none);
        GUI.color = oldColor;

        string ammo = weapon != null
            ? $"BALAS  {weapon.MagazineAmmo} / {weapon.ReserveAmmo}"
            : "ARMA SIN ASIGNAR";
        GUI.Label(new Rect(panelPosition.x + 10f, y + 39f, panelWidth - 20f, 22f), ammo);

        if (health != null && health.IsDead)
        {
            GUI.Box(new Rect(Screen.width * 0.5f - 115f, Screen.height * 0.5f - 32f, 230f, 64f), "ELIMINADO");
        }
    }
}
