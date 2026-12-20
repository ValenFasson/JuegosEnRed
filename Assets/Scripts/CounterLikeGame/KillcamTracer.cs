using UnityEngine;

// Solo geometria de la bala. No ejecuta Bullet.Update ni genera impactos de juego.
internal sealed class KillcamTracer
{
    private readonly Transform mesh;
    private readonly LineRenderer trail;
    private Vector3 origin, end;
    private float start, duration;

    public KillcamTracer(Transform parent, MeshRenderer source)
    {
        mesh = Object.Instantiate(source.transform, parent);
        mesh.name = "Replay bullet";
        trail = new GameObject("Replay trail").AddComponent<LineRenderer>();
        trail.transform.SetParent(parent, false);
        trail.sharedMaterial = source.sharedMaterial;
        trail.useWorldSpace = true;
        trail.positionCount = 2;
        trail.startWidth = .003f;
        trail.endWidth = .035f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    public bool Available => !trail.enabled;

    public void Launch(Vector3 from, Vector3 to, float at, float seconds)
    {
        origin = from;
        end = to;
        start = at;
        duration = Mathf.Max(.01f, seconds);
        Vector3 delta = end - origin;
        if (delta.sqrMagnitude > .0001f) mesh.rotation = Quaternion.LookRotation(delta);
        trail.enabled = true;
    }

    public void Sample(float time)
    {
        if (Available) return;
        float age = time - start;
        mesh.gameObject.SetActive(age < duration);
        if (age >= duration + .06f)
        {
            trail.enabled = false;
            return;
        }
        mesh.position = Vector3.Lerp(origin, end, age / duration);
        trail.SetPosition(0, Vector3.Lerp(origin, end, (age - .06f) / duration));
        trail.SetPosition(1, mesh.position);
    }
}
