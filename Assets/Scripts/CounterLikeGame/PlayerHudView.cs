using static CombatUi;
using Photon.Pun;
using Shooter.Players;
using Shooter.Rounds;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class PlayerHudView : MonoBehaviour
{
    private PlayerHealth health;
    private PlayerWeaponController weapon;
    private NetworkPlayerStats stats;
    private PlayerMovement movement;
    private ShooterPlayer avatar;
    private ScopeOverlay scope;
    private Camera view;
    private DamageNumbers damageNumbers;
    private RectTransform content;
    private CombatReticle reticle;
    private TMP_Text hp, gun, magazine, reserve, hint, prompt, effects;
    private Image life, trail, extra, ammo, progress, crossH, crossV;
    private float nextEffectUpdate;
    private string displayedName;
    private bool displayedDual;
    private bool weaponLabelDirty = true;
    private int displayedHealth = -1;
    private int displayedMagazine = -1;
    private int displayedReserve = -1;
    private bool english;


    public void Bind(GameObject player)
    {
        health = player.GetComponent<PlayerHealth>();
        weapon = player.GetComponent<PlayerWeaponController>();
        movement = player.GetComponent<PlayerMovement>();
        stats = player.GetComponent<NetworkPlayerStats>();
        avatar = player.GetComponent<ShooterPlayer>();
        scope = player.GetComponentInChildren<ScopeOverlay>(true);
        view = player.GetComponentInChildren<Camera>(true);
        Build();
        damageNumbers = new DamageNumbers((RectTransform)transform);
        content.gameObject.SetActive(false);
    }

    private void OnEnable() => PlayerHealth.HitConfirmed += OnHit;
    private void OnDisable() => PlayerHealth.HitConfirmed -= OnHit;

    private void OnHit(PlayerHealth target, int attacker, Vector3 incoming, bool lethal, Vector3 point, float amount)
    {
        if (reticle == null) return;
        if (target == health) reticle.Warn(incoming);
        else if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer?.ActorNumber == attacker)
        {
            reticle.ConfirmHit(lethal);
            damageNumbers.Show(target, weapon.CurrentGun, point, amount, lethal);
        }
    }

    private void LateUpdate()
    {
        // El ultimo impacto puede llegar cuando ya termino la ronda.
        damageNumbers.Update(view, !Shooter.Flow.ShooterFlowHud.IsLeaveOpen && health != null && !health.IsDead);
        bool show = health != null && !health.IsDead && weapon != null &&
            (avatar == null || !avatar.IsLobbyAvatar) && RoundCombatContext.CanLocalPlay &&
            !Shooter.Flow.ShooterFlowHud.IsLeaveOpen;
        if (content.gameObject.activeSelf != show)
        {
            content.gameObject.SetActive(show);
            if (show)
            {
                Fill(trail, 0);
                nextEffectUpdate = 0;
            }
        }
        if (!show) return;

        if (!LocalizationSettings.InitializationOperation.IsDone)
            return;

        bool en = LocalizationSettings.InitializationOperation.IsDone &&
            LocalizationSettings.SelectedLocale?.Identifier.Code == "en";
        if (english != en)
        {
            english = en;
            weaponLabelDirty = true;
            nextEffectUpdate = 0;
        }

        UpdateHealth();
        UpdateWeapon();
        UpdateEffects();
        float motion = movement == null ? 0 : Mathf.Clamp01(movement.Velocity.magnitude / 9f);
        float kick = Mathf.Clamp01(1 - (Time.time - weapon.LastShotTime) / .18f);
        float gap = (weapon.IsAiming ? 4 : 7 + motion * 5) + kick * 9;
        reticle.Refresh(view != null ? view.transform.forward : health.transform.forward, gap, ShooterCombatLifecycle.InputAvailable, scope != null && scope.IsScoped);
    }

    private void UpdateHealth()
    {
        float max = Mathf.Max(1, health.MaximumHealth);
        float ratio = Mathf.Clamp01(health.CurrentHealth / max);
        int value = Mathf.CeilToInt(health.CurrentHealth);
        if (displayedHealth != value)
        {
            hp.SetText("{0}", value);
            displayedHealth = value;
        }
        Color tint = ratio <= .25f ? Red : ratio <= .5f ? Amber : Mint;
        crossH.color = crossV.color = tint;
        life.color = tint;
        hp.color = ratio <= .25f ? Red : Color.white;
        Fill(life, ratio);
        Fill(trail, Mathf.Max(ratio, trail.rectTransform.anchorMax.x - Time.deltaTime * .55f));
        Fill(extra, Mathf.Clamp01(health.CurrentHealth / max - 1));
    }

    private void UpdateWeapon()
    {
        GunDefinition current = weapon.CurrentGun;
        string weaponName = current != null ? current.DisplayName : "";
        if (weaponLabelDirty || weaponName != displayedName || weapon.IsDual != displayedDual)
        {
            weaponLabelDirty = false;
            displayedName = weaponName;
            displayedDual = weapon.IsDual;
            gun.text = current == null ?
    Localize("CombatUnarmed") :
    (displayedDual ? "2x " : "") +
    weaponName.ToUpperInvariant();
        }

        int rounds = weapon.MagazineAmmo;
        int spare = weapon.ReserveAmmo;
        bool low = current != null && rounds <= weapon.MagazineSize / 3;
        Color tint = rounds == 0 ? Red : low ? Amber : Color.white;
        if (current != null)
        {
            if (displayedMagazine != rounds) magazine.SetText("{0}", rounds);
            if (displayedReserve != spare) reserve.SetText("/ {0}", spare);
            displayedMagazine = rounds;
            displayedReserve = spare;
        }
        else
        {
            displayedMagazine = displayedReserve = -1;
            magazine.text = "--";
            reserve.text = "";
        }
        magazine.color = current == null ? Ice : tint;
        ammo.color = low ? tint : Amber;
        Fill(ammo, current == null ? 0 : (float)rounds / Mathf.Max(1, weapon.MagazineSize));

        bool loading = current != null && weapon.IsReloading;
        string message = "";
        if (loading)
            message = Localize("CombatReloading");
        else if (low && spare > 0)
            message = Localize("CombatReloadPrompt");
        else if (low && rounds == 0)
            message = Localize("CombatOutOfAmmo");
        hint.color = loading ? Mint : tint;
        Message(hint, message);
        Fill(progress, weapon.ReloadProgress);
        Message(prompt, weapon.GetPickupPrompt());
    }

    private void UpdateEffects()
    {
        if (stats == null || Time.unscaledTime < nextEffectUpdate) return;
        nextEffectUpdate = Time.unscaledTime + .2f;
        string text = "";
        if (stats.SpeedSecondsRemaining > 0)
            text += Localize("PowerUpSpeed").ToUpperInvariant()
                + $" x{stats.SpeedMultiplier:0.#}  "
                + $"{stats.SpeedSecondsRemaining:0}s   ";

        if (stats.DamageSecondsRemaining > 0)
            text += Localize("PowerUpDamage").ToUpperInvariant()
                + $" x{stats.DamageMultiplier:0.#}  "
                + $"{stats.DamageSecondsRemaining:0}s   ";

        if (stats.OverhealHealth > 0)
            text += Localize("PowerUpOverheal")
                + $" +{stats.OverhealHealth:0}  "
                + $"{stats.OverhealSecondsRemaining:0}s";
        Message(effects, text.Trim());
    }

    private static void Message(TMP_Text label, string text)
    {
        GameObject plate = label.transform.parent.gameObject;
        if (plate.activeSelf != (text.Length > 0)) plate.SetActive(text.Length > 0);
        label.text = text;
    }

    private void Build()
    {
        content = Rect(transform, "Combat", 0, 0, 0, 0);
        Stretch(content);
        RectTransform aim = Rect(content, "Sight", 0, 0, 0, 0);
        Stretch(aim);
        reticle = aim.gameObject.AddComponent<CombatReticle>();
        reticle.raycastTarget = false;

        var left = Box(content, "Vitals", 204, 68, 344, 88, Panel).rectTransform;
        left.anchorMin = left.anchorMax = Vector2.zero;
        Box(left, "Accent", -169, 0, 6, 88, Mint);
        crossH = Box(left, "Cross", -131, 1, 32, 10, Mint);
        crossV = Box(left, "Cross", -131, 1, 10, 32, Mint);
        hp = Label(left, "HP", -58, 0, 96, 66, 49, Color.white);
        var healthTrack = Box(left, "Health", 78, -4, 144, 18, Track).rectTransform;
        trail = Bar(healthTrack, "Damage", Color.white);
        life = Bar(healthTrack, "Life", Mint);
        for (int i = 1; i < 10; i++)
            Box(healthTrack, "Tick", -72 + 14.4f * i, 0, 2, 18, Panel);
        extra = Bar(Rect(left, "Bonus", 78, 12, 144, 5), "Overheal", Color.cyan);

        var right = Box(content, "Weapon", -224, 68, 384, 88, Panel).rectTransform;
        right.anchorMin = right.anchorMax = Vector2.right;
        Box(right, "Accent", 189, 0, 6, 88, Amber);
        gun = Label(right, "Weapon name", -92, 10, 158, 36, 23, Ice, TextAlignmentOptions.Left);
        ammo = Bar(Box(right, "Rounds", -92, -15, 158, 7, Track).rectTransform, "Remaining", Amber);
        magazine = Label(right, "Magazine", 43, 0, 100, 70, 52, Color.white);
        reserve = Label(right, "Reserve", 134, -6, 83, 40, 26, Ice, TextAlignmentOptions.Left);

        hint = Notice("Reload", -177, 238, Amber);
        progress = Bar(Rect(hint.transform.parent, "Progress", 0, -20, 238, 4), "Elapsed", Mint);
        prompt = Notice("Pickup", -235, 370, Color.white);
        effects = Notice("Effects", 68, 560, Mint);
        var buffs = (RectTransform)effects.transform.parent;
        buffs.anchorMin = buffs.anchorMax = new Vector2(.5f, 0);
    }

    private TMP_Text Notice(string name, float y, float width, Color tint)
    {
        var plate = Box(content, name, 0, y, width, 44, Panel).rectTransform;
        var label = Label(plate, "Text", 0, 0, width - 20, 38, 20, tint);
        plate.gameObject.SetActive(false);
        return label;
    }
    private static string Localize(string key)
    {
        return LocalizationSettings.StringDatabase
            .GetLocalizedString("UI", key);
    }
    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Image Bar(Transform parent, string name, Color tint)
    {
        var bar = Box(parent, name, 0, 0, 0, 0, tint);
        Stretch(bar.rectTransform);
        return bar;
    }

    private static void Fill(Image bar, float value)
    {
        Vector2 max = new Vector2(value, 1);
        if (bar.rectTransform.anchorMax != max) bar.rectTransform.anchorMax = max;
    }
}
