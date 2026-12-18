using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD del jugador local, hecho con Canvas: prefab Assets/Prefabs/UI/PlayerHUD.prefab.
/// Todo lo visual (posiciones, tamanos, colores, fuentes) se edita en ese prefab;
/// este script solo actualiza los valores cada frame.
///
/// Las barras se llenan moviendo el anchorMax.x del relleno (0 = vacio, 1 = lleno),
/// asi en el editor se ven como un rectangulo normal que podes estirar.
/// </summary>
public sealed class PlayerHudView : MonoBehaviour
{
    [Header("Vida")]
    [SerializeField] private RectTransform healthFill;
    [SerializeField] private Image healthFillImage;
    [SerializeField] private RectTransform healthTrail;
    [SerializeField] private RectTransform overhealFill;
    [SerializeField] private TMP_Text healthPercentText;
    [Tooltip("Color con la vida llena.")]
    [SerializeField] private Color fullHealthColor = new Color(0.2f, 0.85f, 0.25f);
    [Tooltip("Color con la vida a la mitad.")]
    [SerializeField] private Color halfHealthColor = new Color(0.95f, 0.85f, 0.15f);
    [Tooltip("Color con poca vida.")]
    [SerializeField] private Color lowHealthColor = new Color(0.9f, 0.15f, 0.12f);
    [Tooltip("Por debajo de este porcentaje (0 a 1) la barra titila.")]
    [SerializeField] private float blinkBelow = 0.25f;
    [Tooltip("Que tan rapido baja la franja blanca de dano recibido (barras por segundo).")]
    [SerializeField] private float damageTrailSpeed = 0.6f;

    [Header("Arma")]
    [SerializeField] private TMP_Text gunNameText;
    [SerializeField] private TMP_Text magazineText;
    [SerializeField] private TMP_Text reserveText;
    [SerializeField] private TMP_Text reloadHintText;
    [SerializeField] private Color magazineColor = Color.white;
    [Tooltip("Color del cargador cuando queda un tercio o menos.")]
    [SerializeField] private Color lowAmmoColor = new Color(1f, 0.45f, 0.35f);

    [Header("Centro de la pantalla")]
    [SerializeField] private GameObject crosshair;
    [Tooltip("Cartel \"[F] Agarrar ...\" abajo de la mira.")]
    [SerializeField] private TMP_Text pickupPromptText;
    [SerializeField] private GameObject eliminatedPanel;
    [Tooltip("Mira del sniper (circulo negro + cruz). Se prende al apuntar con un arma con scope.")]
    [SerializeField] private GameObject scopeOverlay;

    [Header("Power ups")]
    [SerializeField] private TMP_Text effectsText;

    private PlayerHealth health;
    private PlayerWeaponController weapon;
    private NetworkPlayerStats stats;
    private ScopeOverlay scope;
    private float trailRatio = 1f;

    public void Bind(GameObject player)
    {
        health = player.GetComponent<PlayerHealth>();
        weapon = player.GetComponent<PlayerWeaponController>();
        stats = player.GetComponent<NetworkPlayerStats>();
        scope = player.GetComponentInChildren<ScopeOverlay>(true);
        trailRatio = GetHealthRatio();
        Update();
    }

    private void Update()
    {
        UpdateHealth();
        UpdateWeapon();
        UpdateEffects();

        bool dead = health != null && health.IsDead;
        bool scoped = scope != null && scope.IsScoped && !dead;

        SetActive(scopeOverlay, scoped);
        SetActive(crosshair, ShooterCombatLifecycle.InputAvailable && !dead && !scoped);
        SetActive(eliminatedPanel, dead);

        if (pickupPromptText != null)
        {
            string prompt = weapon != null && !dead ? weapon.PickupPrompt : "";
            SetActive(pickupPromptText.gameObject, prompt != "");
            pickupPromptText.text = prompt;
        }
    }

    // =====================================================================
    // Vida
    // =====================================================================

    private float GetHealthRatio()
    {
        if (health == null || health.MaximumHealth <= 0f) return 0f;
        return Mathf.Clamp01(health.CurrentHealth / health.MaximumHealth);
    }

    private void UpdateHealth()
    {
        float ratio = GetHealthRatio();

        // La franja blanca baja despacio (asi ves cuanto te sacaron) y sube al toque.
        trailRatio = ratio > trailRatio ? ratio : Mathf.MoveTowards(trailRatio, ratio, damageTrailSpeed * Time.deltaTime);

        SetFill(healthFill, ratio);
        SetFill(healthTrail, trailRatio);

        if (healthFillImage != null)
        {
            // Verde -> amarillo -> rojo.
            Color color = ratio >= 0.5f
                ? Color.Lerp(halfHealthColor, fullHealthColor, (ratio - 0.5f) * 2f)
                : Color.Lerp(lowHealthColor, halfHealthColor, ratio * 2f);
            if (ratio <= blinkBelow && ratio > 0f)
                color *= 0.7f + 0.3f * Mathf.Abs(Mathf.Sin(Time.time * 6f));
            color.a = 1f;
            healthFillImage.color = color;
        }

        if (overhealFill != null)
        {
            float extra = stats != null && health != null && health.MaximumHealth > 0f
                ? Mathf.Clamp01(stats.OverhealHealth / health.MaximumHealth) : 0f;
            SetActive(overhealFill.gameObject, extra > 0f);
            SetFill(overhealFill, extra);
        }

        if (healthPercentText != null)
        {
            int percent = 0;
            if (health != null && health.CurrentHealth > 0f && health.MaximumHealth > 0f)
                percent = Mathf.CeilToInt(health.CurrentHealth / health.MaximumHealth * 100f);
            healthPercentText.text = percent + "%";
        }
    }

    private static void SetFill(RectTransform fill, float ratio)
    {
        if (fill == null) return;
        Vector2 max = fill.anchorMax;
        if (Mathf.Approximately(max.x, ratio)) return;
        max.x = ratio;
        fill.anchorMax = max;
    }

    // =====================================================================
    // Arma
    // =====================================================================

    private void UpdateWeapon()
    {
        bool hasGun = weapon != null && weapon.CurrentGun != null;

        if (gunNameText != null)
            gunNameText.text = hasGun ? weapon.CurrentGun.GunName.ToUpper() : "SIN ARMA";

        if (magazineText != null)
        {
            SetActive(magazineText.gameObject, hasGun);
            if (hasGun)
            {
                magazineText.text = weapon.MagazineAmmo.ToString();
                magazineText.color = weapon.MagazineAmmo <= weapon.MagazineSize / 3 ? lowAmmoColor : magazineColor;
            }
        }

        if (reserveText != null)
        {
            SetActive(reserveText.gameObject, hasGun);
            if (hasGun) reserveText.text = "/ " + weapon.ReserveAmmo;
        }

        if (reloadHintText != null)
        {
            string hint = hasGun ? GetReloadHint() : "";
            SetActive(reloadHintText.gameObject, hint != "");
            reloadHintText.text = hint;
        }
    }

    /// <summary>"[R] Recargar", "Recargando..." o "Sin balas".</summary>
    private string GetReloadHint()
    {
        if (weapon.IsReloading)
            return "Recargando...";
        if (weapon.MagazineAmmo == 0 && weapon.ReserveAmmo == 0)
            return "Sin balas";
        if (weapon.MagazineAmmo <= weapon.MagazineSize / 3 && weapon.ReserveAmmo > 0)
            return "[R] Recargar"; // aparece cuando queda un tercio del cargador o menos
        return "";
    }

    // =====================================================================
    // Power ups
    // =====================================================================

    private void UpdateEffects()
    {
        if (effectsText == null) return;

        string effects = "";
        if (stats != null)
        {
            if (stats.SpeedSecondsRemaining > 0f) effects += $"Velocidad x{stats.SpeedMultiplier:0.#} {stats.SpeedSecondsRemaining:0}s   ";
            if (stats.DamageSecondsRemaining > 0f) effects += $"Daño x{stats.DamageMultiplier:0.#} {stats.DamageSecondsRemaining:0}s   ";
            if (stats.OverhealHealth > 0f) effects += $"Vida extra +{stats.OverhealHealth:0} {stats.OverhealSecondsRemaining:0}s";
        }
        SetActive(effectsText.gameObject, effects != "");
        effectsText.text = effects.Trim();
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }
}
