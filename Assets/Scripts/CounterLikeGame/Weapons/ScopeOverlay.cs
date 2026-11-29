using UnityEngine;

/// <summary>
/// Mira de francotirador: cuando apuntas con un arma que tiene "Use Scope",
/// se esconde el arma y se dibuja un circulo negro con una cruz en el medio.
/// Va en la camara del jugador.
/// </summary>
public class ScopeOverlay : MonoBehaviour
{
    [Tooltip("El objeto con las armas en primera persona (WeaponHolder). Se esconde al mirar por la mira.")]
    [SerializeField] private GameObject weaponHolder;
    [Tooltip("Segundos apuntando antes de que aparezca la mira (lo que tarda en subir el arma).")]
    [SerializeField] private float scopeDelay = 0.12f;
    [SerializeField] private Color lineColor = Color.black;

    private PlayerWeaponController weapon;
    private float aimTimer;
    private bool isScoped;
    private Texture2D circleTexture;

    private void Awake()
    {
        weapon = GetComponentInParent<PlayerWeaponController>();
        circleTexture = CreateCircleTexture(256);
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

    private void OnGUI()
    {
        if (!isScoped)
            return;

        float size = Screen.height;
        float left = (Screen.width - size) * 0.5f;

        Color oldColor = GUI.color;
        GUI.color = lineColor;

        // Bandas negras a los costados del circulo.
        GUI.DrawTexture(new Rect(0f, 0f, left + 1f, Screen.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(left + size - 1f, 0f, left + 1f, Screen.height), Texture2D.whiteTexture);

        // El circulo (negro afuera, transparente adentro).
        GUI.DrawTexture(new Rect(left, 0f, size, size), circleTexture);

        // La cruz.
        float centerX = Screen.width * 0.5f;
        float centerY = Screen.height * 0.5f;
        GUI.DrawTexture(new Rect(left, centerY - 1f, size, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(centerX - 1f, 0f, 2f, size), Texture2D.whiteTexture);

        GUI.color = oldColor;
    }

    /// <summary>Textura cuadrada: blanca afuera del circulo, transparente adentro.</summary>
    private static Texture2D CreateCircleTexture(int size)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float radius = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), new Vector2(radius, radius));

                // Un borde suave de 2 pixeles para que no se vea serruchado.
                float alpha = Mathf.Clamp01((distance - (radius - 2f)) / 2f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return texture;
    }

    private void OnDisable()
    {
        if (weaponHolder != null)
            weaponHolder.SetActive(true);
    }
}
