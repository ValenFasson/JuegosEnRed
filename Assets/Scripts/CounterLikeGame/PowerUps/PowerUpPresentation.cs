using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PowerUpPickup))]
public class PowerUpPresentation : MonoBehaviour
{
    [SerializeField] private Transform floatingSymbol;
    [SerializeField, Min(0f)] private float floatHeight = 0.07f;
    [SerializeField, Min(0f)] private float floatFrequency = 0.65f;
    [SerializeField] private float rotationSpeed = 32f;

    private PowerUpPickup pickup;
    private Vector3 restPosition;
    private Quaternion restRotation;
    private float phase;

    private void Awake()
    {
        InitializePose();
    }

    private void InitializePose()
    {
        pickup = GetComponent<PowerUpPickup>();
        if (floatingSymbol == null) return;
        restPosition = floatingSymbol.localPosition;
        restRotation = floatingSymbol.localRotation;
        Vector3 position = transform.position;
        phase = Mathf.Repeat(position.x * 0.73f + position.z * 1.17f, Mathf.PI * 2f);
    }

    public void ConfigureFrom(PowerUpPresentation source, Transform symbol)
    {
        floatHeight = source.floatHeight;
        floatFrequency = source.floatFrequency;
        rotationSpeed = source.rotationSpeed;
        SetFloatingSymbol(symbol);
    }

    public void SetFloatingSymbol(Transform symbol)
    {
        floatingSymbol = symbol;
        InitializePose();
    }

    private void Update()
    {
        if (floatingSymbol == null || !pickup.IsAvailable) return;
        float time = Time.time;
        floatingSymbol.localPosition = restPosition + Vector3.up * (Mathf.Sin(time * floatFrequency * Mathf.PI * 2f + phase) * floatHeight);
        floatingSymbol.localRotation = restRotation * Quaternion.Euler(0f, time * rotationSpeed, 0f);
    }
}
