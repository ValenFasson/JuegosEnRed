using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static CombatUi;

// Reutiliza los textos del Canvas local. Cada objetivo tiene su propia rafaga.
internal sealed class DamageNumbers
{
    private const float BurstGap = .45f;
    private const float Lifetime = 1f;
    private readonly RectTransform canvas;
    private readonly List<Entry> entries = new List<Entry>();

    private sealed class Entry
    {
        public TMP_Text label;
        public PlayerHealth target;
        public GunDefinition gun;
        public Vector3 point;
        public float lastHit;
        public float total;
    }

    public DamageNumbers(RectTransform canvas) => this.canvas = canvas;

    public void Show(PlayerHealth target, GunDefinition gun, Vector3 point, float amount, bool lethal)
    {
        if (amount <= 0) return;
        float now = Time.unscaledTime;
        Entry entry = null;
        foreach (Entry candidate in entries)
        {
            if (candidate.target == target)
            {
                entry = candidate;
                break;
            }
            if (candidate.target == null || now - candidate.lastHit >= Lifetime)
                entry = candidate;
        }
        if (entry == null)
        {
            var label = Label(canvas, "Damage", 0, 0, 160, 60, 36, Amber);
            label.outlineColor = new Color32(5, 13, 22, 255);
            label.outlineWidth = .22f;
            entry = new Entry { label = label };
            entries.Add(entry);
        }

        if (entry.target != target || entry.gun != gun || now - entry.lastHit > BurstGap)
            entry.total = 0;
        entry.target = target;
        entry.gun = gun;
        entry.point = point;
        entry.lastHit = now;
        entry.total += amount;
        entry.label.SetText("{0}", Mathf.Max(1, Mathf.Round(entry.total)));
        entry.label.color = lethal ? Red : Amber;
    }

    public void Update(Camera view, bool visible)
    {
        foreach (Entry entry in entries)
        {
            float age = Time.unscaledTime - entry.lastHit;
            if (age >= Lifetime || view == null || !visible)
            {
                entry.label.gameObject.SetActive(false);
                continue;
            }

            Vector3 pos = view.WorldToViewportPoint(entry.point);
            bool onScreen = pos.z > 0 && pos.x >= 0 && pos.x <= 1 && pos.y >= 0 && pos.y <= 1;
            entry.label.gameObject.SetActive(onScreen);
            if (!onScreen) continue;

            RectTransform rect = entry.label.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(pos.x, pos.y);
            rect.anchoredPosition = new Vector2(0, 44 + age * 46);
            rect.localScale = Vector3.one * (1 + .28f * Mathf.Clamp01(1 - age / .14f));
            entry.label.alpha = Mathf.Clamp01((Lifetime - age) / .35f);
        }
    }
}
