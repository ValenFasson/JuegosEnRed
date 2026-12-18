using UnityEngine;

/// <summary>
/// Mira de francotirador: cuando apuntas con un arma que tiene "Use Scope",
/// se esconde el arma. El circulo negro con la cruz lo muestra el PlayerHUD (Canvas).
/// Va en la camara del jugador.
/// </summary>
public class ScopeOverlay : MonoBehaviour
{
    [Tooltip("El objeto con las armas en primera persona (WeaponHolder). Se esconde al mirar por la mira.")]
    [SerializeField] private GameObject weaponHolder;
    [Tooltip("Segundos apuntando antes de que aparezca la mira (lo que tarda en subir el arma).")]
    [SerializeField] private float scopeDelay = 0.12f;

    private PlayerWeaponController weapon;
    private float aimTimer;
    private bool isScoped;

    /// <summary>True mientras se esta mirando por la mira (lo lee el PlayerHUD).</summary>
    public bool IsScoped { get { return isScoped; } }

    private void Awake()
    {
        weapon = GetComponentInParent<PlayerWeaponController>();
    }

    private void Update()
    {
        bool aimingWithScope = weapon != null && weapon.IsAiming &&
                               weapon.CurrentGun != null && weapon.CurrentGun.UseScope;

        if (aimingWithScope)
            aimTimer += Time.deltaTime;
        else
            aimTimer = 0f;

        isScoped = aimTimer >= scopeDelay;

        // Con la mira puesta no se ve el arma (estarias mirando "a traves" de ella).
        if (weaponHolder != null && weaponHolder.activeSelf == isScoped)
            weaponHolder.SetActive(!isScoped);
    }

    private void OnDisable()
    {
        if (weaponHolder != null)
            weaponHolder.SetActive(true);
    }
}
