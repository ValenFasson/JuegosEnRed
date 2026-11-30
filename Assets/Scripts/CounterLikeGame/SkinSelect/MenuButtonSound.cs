using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Sonidos de un boton. Va en el mismo objeto que el Button.</summary>
public class MenuButtonSound : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
{
    [SerializeField] private MenuAudio menuAudio;
    [Tooltip("Opcional: sonido propio de este boton. Vacio = el click comun de MenuAudio.")]
    [SerializeField] private AudioClip ownClick;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button.interactable)
            menuAudio.PlayHover();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (button.interactable)
            menuAudio.PlayClick(ownClick);
    }
}
