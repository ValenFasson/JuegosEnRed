using UnityEngine;

/// <summary>
/// Audio de la pantalla de seleccion: un tema de fondo y los sonidos de los botones.
/// Todo se elige en el Inspector. Los botones lo usan a traves de MenuButtonSound.
/// </summary>
public class MenuAudio : MonoBehaviour
{
    [Header("Tema de fondo")]
    [SerializeField] private AudioClip music;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.5f;

    [Header("Botones")]
    [Tooltip("Al pasar el mouse por arriba.")]
    [SerializeField] private AudioClip hover;
    [Tooltip("Al hacer click.")]
    [SerializeField] private AudioClip click;
    [SerializeField, Range(0f, 1f)] private float buttonVolume = 0.8f;

    private AudioSource musicSource;
    private AudioSource buttonSource;

    private void Awake()
    {
        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.loop = true;
        musicSource.playOnAwake = false;

        buttonSource = gameObject.AddComponent<AudioSource>();
        buttonSource.playOnAwake = false;
    }

    private void Start()
    {
        if (music == null)
            return;

        musicSource.clip = music;
        musicSource.Play();
    }

    private void Update()
    {
        // Aca y no en Start, asi se puede mover el volumen en el Inspector mientras suena.
        musicSource.volume = musicVolume;
    }

    public void PlayHover()
    {
        Play(hover);
    }

    /// <summary>Si el boton tiene un sonido propio suena ese; si no, el click comun.</summary>
    public void PlayClick(AudioClip ownClip)
    {
        if (ownClip != null)
            Play(ownClip);
        else
            Play(click);
    }

    private void Play(AudioClip clip)
    {
        if (clip != null)
            buttonSource.PlayOneShot(clip, buttonVolume);
    }
}
