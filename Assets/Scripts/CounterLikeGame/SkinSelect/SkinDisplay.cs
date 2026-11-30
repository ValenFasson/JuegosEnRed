using UnityEngine;

/// <summary>
/// Un lugar de la calle donde se muestra un personaje bailando (pantalla de seleccion).
/// Cada vez que se muestra uno nuevo, elige un baile al azar.
///
/// Los bailes son estados del Animator llamados "Dance_1", "Dance_2", "Dance_3"...
/// Para agregar uno: sumar el estado con el numero siguiente y subir Dance Count.
/// </summary>
public class SkinDisplay : MonoBehaviour
{
    [SerializeField] private RuntimeAnimatorController danceController;
    [Tooltip("Cuantos estados Dance_N hay en el Animator.")]
    [SerializeField] private int danceCount = 1;

    private GameObject character;
    private GameObject shownPrefab;
    private int lastDance;

    /// <summary>Muestra un modelo (null = dejar el lugar vacio). Si ya se esta mostrando, no hace nada.</summary>
    public void Show(GameObject prefab)
    {
        if (prefab == shownPrefab)
            return;

        shownPrefab = prefab;

        if (character != null)
            Destroy(character);

        character = null;
        if (prefab == null)
            return;

        character = Instantiate(prefab, transform);
        character.transform.localPosition = Vector3.zero;
        character.transform.localRotation = Quaternion.identity;

        Animator animator = character.GetComponent<Animator>();
        animator.runtimeAnimatorController = danceController;
        animator.applyRootMotion = false; // que no se vaya bailando del lugar
        animator.Play("Dance_" + PickDance());
    }

    /// <summary>Un baile al azar, distinto del ultimo.</summary>
    private int PickDance()
    {
        int dance = Random.Range(1, danceCount + 1);

        while (dance == lastDance && danceCount > 1)
            dance = Random.Range(1, danceCount + 1);

        lastDance = dance;
        return dance;
    }
}
