using UnityEngine;
using UnityEngine.UI;

// Una sola malla UI para la mira, el visor, los impactos y el dano entrante.
[ExecuteAlways, RequireComponent(typeof(CanvasRenderer))]
public sealed class CombatReticle : MaskableGraphic
{
    private const float ThreatDuration = 1.15f;
    private struct Threat
    {
        public Vector3 direction;
        public float until;
    }

    private readonly Threat[] threats = new Threat[4];
    private float hitUntil;
    private bool kill;
    private bool scope;
    private bool visible;
    private float gap;
    private Vector3 forward;
    private float now;
    private static readonly Color Ink = new Color(.02f, .035f, .06f, .85f);

    public void ConfirmHit(bool lethal)
    {
        kill = lethal;
        hitUntil = Time.unscaledTime + (kill ? .38f : .19f);
        SetVerticesDirty();
    }

    public void Warn(Vector3 direction)
    {
        direction.y = 0;
        direction.Normalize();
        int slot = 0;
        for (int i = 0; i < threats.Length; i++)
        {
            // Los perdigones de un mismo disparo comparten indicador.
            if (Vector3.Dot(threats[i].direction, direction) > .95f)
            {
                slot = i;
                break;
            }
            if (threats[i].until < threats[slot].until) slot = i;
        }
        threats[slot] = new Threat { direction = direction, until = Time.unscaledTime + ThreatDuration };
        SetVerticesDirty();
    }

    public void Refresh(Vector3 facing, float spread, bool show, bool scoped)
    {
        bool dirty = visible != show || scope != scoped || !Mathf.Approximately(gap, spread) || hitUntil > now;
        foreach (Threat threat in threats) dirty |= threat.until > now;
        now = Time.unscaledTime;
        visible = show;
        scope = scoped;
        gap = spread;
        facing.y = 0;
        forward = facing.normalized;
        if (dirty) SetVerticesDirty();
    }

    protected override void OnDisable()
    {
        System.Array.Clear(threats, 0, threats.Length);
        hitUntil = 0;
        base.OnDisable();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (scope) DrawScope(mesh);
        else if (visible)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 axis = Axis(i * 90);
                Stroke(mesh, axis, gap - 1, gap + 11, 4.5f, Ink);
                Stroke(mesh, axis, gap, gap + 10, 2.4f, Color.white);
            }
            Stroke(mesh, Vector2.up, -2.5f, 2.5f, 5, Ink);
            Stroke(mesh, Vector2.up, -1.5f, 1.5f, 3, Color.white);
        }

        if (hitUntil > now)
        {
            Color tint = kill ? new Color(1, .22f, .16f) : Color.white;
            tint.a = Mathf.Clamp01((hitUntil - now) * 10);
            for (int i = 0; i < 4; i++)
            {
                Vector2 axis = Axis(i * 90 + 45);
                Stroke(mesh, axis, 10, 26, 5, new Color(0, 0, 0, tint.a * .7f));
                Stroke(mesh, axis, 11, 25, 3, tint);
            }
        }

        foreach (Threat threat in threats)
        {
            if (threat.until <= now) continue;
            float angle = Vector3.SignedAngle(forward, threat.direction, Vector3.up);
            float alpha = Mathf.Clamp01((threat.until - now) * 2);
            for (int i = -12; i < 12; i++)
            {
                Vector2 a = Axis(angle + i * 2);
                Vector2 b = Axis(angle + (i + 1) * 2);
                float r1 = 137 - Mathf.Abs(i);
                float r2 = 137 - Mathf.Abs(i + 1);
                Quad(mesh, a * 124, a * r1, b * r2, b * 124, new Color(1, .09f, .045f, alpha));
                Quad(mesh, a * 122, a * 124, b * 124, b * 122, new Color(.23f, 0, 0, alpha));
            }
        }
    }

    private void DrawScope(VertexHelper mesh)
    {
        Vector2 size = rectTransform.rect.size;
        float radius = Mathf.Min(size.x, size.y) * .45f;
        float outer = size.magnitude * .52f;
        for (int i = 0; i < 128; i++)
        {
            Vector2 a = Axis(i * 360f / 128);
            Vector2 b = Axis((i + 1) * 360f / 128);
            Quad(mesh, a * radius, a * outer, b * outer, b * radius, Color.black);
        }
        for (int i = 0; i < 4; i++)
        {
            Vector2 axis = Axis(i * 90);
            Stroke(mesh, axis, 3, radius, 2, Color.black);
            Stroke(mesh, axis, radius * .55f, radius, 7, Color.black);
        }
        Stroke(mesh, Vector2.up, -2, 2, 4, Color.red);
    }

    private static Vector2 Axis(float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
    }

    private static void Stroke(VertexHelper mesh, Vector2 axis, float start, float end, float width, Color tint)
    {
        Vector2 side = Vector2.Perpendicular(axis) * (.5f * width);
        Quad(mesh, axis * start + side, axis * end + side, axis * end - side, axis * start - side, tint);
    }

    private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
    {
        int n = mesh.currentVertCount;
        mesh.AddVert(a, tint, Vector2.zero);
        mesh.AddVert(b, tint, Vector2.zero);
        mesh.AddVert(c, tint, Vector2.zero);
        mesh.AddVert(d, tint, Vector2.zero);
        mesh.AddTriangle(n, n + 1, n + 2);
        mesh.AddTriangle(n, n + 2, n + 3);
    }
}
