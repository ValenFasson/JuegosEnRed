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
    private NetworkPlayerStats stats;

    private bool IsLocalPlayer => !PhotonNetwork.InRoom || photonView.IsMine;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        weapon = GetComponent<PlayerWeaponController>();
        stats = GetComponent<NetworkPlayerStats>();
    }

    private void OnGUI()
    {
        if (!IsLocalPlayer)
            return;

        float y = Screen.height - panelPosition.y - 122f;
        GUI.Box(new Rect(panelPosition.x, y, panelWidth, 114f), GUIContent.none);

        float currentHealth = health != null ? health.CurrentHealth : 0f;
        float maximumHealth = health != null ? health.MaximumHealth : 100f;
        float healthRatio = maximumHealth > 0f ? Mathf.Clamp01(currentHealth / maximumHealth) : 0f;

        GUI.Label(new Rect(panelPosition.x + 10f, y + 5f, panelWidth - 20f, 20f),
            $"VIDA  {Mathf.CeilToInt(currentHealth)} / {Mathf.CeilToInt(maximumHealth)}");

        Color oldColor = GUI.color;
        GUI.color = healthRatio > 0.5f ? new Color(0.2f, 0.85f, 0.25f) : new Color(0.95f, 0.25f, 0.2f);
        GUI.Box(new Rect(panelPosition.x + 10f, y + 27f, (panelWidth - 20f) * healthRatio, 8f), GUIContent.none);
        GUI.color = oldColor;

        string ammo = "SIN ARMA";
        if (weapon != null && weapon.CurrentGun != null)
            ammo = $"{weapon.CurrentGun.GunName.ToUpper()}  {weapon.MagazineAmmo} / {weapon.ReserveAmmo}";
        GUI.Label(new Rect(panelPosition.x + 10f, y + 39f, panelWidth - 20f, 22f), ammo);

        DrawReloadHint(y);

        if (stats != null)
        {
            string effects = "";
            if (stats.SpeedSecondsRemaining > 0f) effects += $"Velocidad x{stats.SpeedMultiplier:0.#} {stats.SpeedSecondsRemaining:0}s  ";
            if (stats.DamageSecondsRemaining > 0f) effects += $"Daño x{stats.DamageMultiplier:0.#} {stats.DamageSecondsRemaining:0}s";
            GUI.Label(new Rect(panelPosition.x + 10f, y + 62f, panelWidth + 100f, 22f), effects);
            if (stats.OverhealHealth > 0f)
                GUI.Label(new Rect(panelPosition.x + 10f, y + 84f, panelWidth - 20f, 22f),
                    $"Vida extra +{stats.OverhealHealth:0}  {stats.OverhealSecondsRemaining:0}s");
        }
        if (ShooterCombatLifecycle.InputAvailable && (health == null || !health.IsDead))
            GUI.Label(new Rect(Screen.width * 0.5f - 3f, Screen.height * 0.5f - 10f, 12f, 22f), "+");

        if (health != null && health.IsDead)
        {
            GUI.Box(new Rect(Screen.width * 0.5f - 115f, Screen.height * 0.5f - 32f, 230f, 64f), "ELIMINADO");
        }
    }

    /// <summary>Cartelito chico a la derecha de las balas: "[R] Recargar", "Recargando..." o "Sin balas".</summary>
    private void DrawReloadHint(float panelY)
    {
        if (weapon == null || weapon.CurrentGun == null)
            return;

        string hint = "";
        if (weapon.IsReloading)
            hint = "Recargando...";
        else if (weapon.MagazineAmmo == 0 && weapon.ReserveAmmo == 0)
            hint = "Sin balas";
        else if (weapon.MagazineAmmo <= weapon.MagazineSize / 3 && weapon.ReserveAmmo > 0)
            hint = "[R] Recargar"; // aparece cuando queda un tercio del cargador o menos

        if (hint == "")
            return;

        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = 11;
        style.normal.textColor = new Color(1f, 0.85f, 0.3f);

        GUI.Label(new Rect(panelPosition.x + panelWidth + 6f, panelY + 41f, 120f, 20f), hint, style);
    }
}
