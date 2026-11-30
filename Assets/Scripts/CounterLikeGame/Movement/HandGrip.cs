using UnityEngine;

/// <summary>
/// Como agarra UNA mano un arma. Se edita en el Inspector de FirstPersonBody.
/// Se puede tocar con el juego en Play y se ve al instante.
/// </summary>
[System.Serializable]
public class HandGrip
{
    [Tooltip("Donde va la muñeca respecto del arma (metros). X: negativo = derecha. Y: arriba. Z: negativo = hacia el cañon.")]
    public Vector3 position;
    [Tooltip("Giro de la mano respecto del arma (grados).")]
    public Vector3 rotation;
    [Tooltip("Cuanto se cierra el indice. 0 = estirado.")]
    [Range(0f, 110f)] public float indexCurl = 25f;
    [Tooltip("Cuanto se cierran los otros tres dedos. 0 = estirados.")]
    [Range(0f, 110f)] public float fingersCurl = 75f;
    [Tooltip("Giro del pulgar (grados).")]
    public Vector3 thumbRotation;
}
