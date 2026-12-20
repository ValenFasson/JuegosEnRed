using Shooter.Players;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Local world-space UI. No PhotonView or additional colliders.
[DefaultExecutionOrder(200)]
public sealed class WeaponNameTag : MonoBehaviour
{
    private Canvas canvas;
    private GunDefinition gun;
    private TextMeshProUGUI label;
    private BoxCollider droppedWeapon;

    internal void BindDroppedWeapon(BoxCollider box) => droppedWeapon = box;

    public static WeaponNameTag Create(Transform owner, GunDefinition gun, BoxCollider dropped = null)
    {
        var root = new GameObject("Weapon Name", typeof(RectTransform), typeof(Canvas), typeof(Image));
        var rect = (RectTransform)root.transform;
        rect.SetParent(owner, false);
        var tag = root.AddComponent<WeaponNameTag>();
        tag.droppedWeapon = dropped;
        tag.canvas = root.GetComponent<Canvas>();
        tag.canvas.renderMode = RenderMode.WorldSpace;
        tag.canvas.enabled = false;

        var background = root.GetComponent<Image>();
        background.color = new Color(0.25f, 0.25f, 0.25f, 0.95f);
        background.raycastTarget = false;

        var label = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI))
            .GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(rect, false);
        tag.gun = gun;
        tag.label = label;
        label.richText = false;
        label.raycastTarget = false;
        label.color = Color.white;
        label.fontSize = 30f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        tag.RefreshName();
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.sizeDelta = Vector2.zero;
        label.rectTransform.anchoredPosition = Vector2.zero;
        return tag;
    }

    private void RefreshName()
    {
        string value = gun.DisplayName;
        if (label.text == value) return;
        label.text = value;
        ((RectTransform)transform).sizeDelta = new Vector2(Mathf.Ceil(label.preferredWidth) + 32f, 48f);
    }

    private void LateUpdate()
    {
        RefreshName();
        Camera view = ShooterPlayer.LocalCamera;
        if (view == null) view = Camera.main;
        canvas.enabled = !FinalKillcam.Playing && view != null && view.isActiveAndEnabled;
        if (!canvas.enabled) return;

        // Stay above the model even when the dropped gun rolls onto its side.
        Vector3 anchor = transform.parent.position + Vector3.up * 1.32f;
        if (droppedWeapon != null)
        {
            Bounds bounds = droppedWeapon.bounds;
            anchor = bounds.center + Vector3.up * (bounds.extents.y + 0.34f);
        }

        transform.SetPositionAndRotation(anchor, view.transform.rotation);
        float distance = Vector3.Distance(view.transform.position, anchor);
        transform.localScale = Vector3.one * Mathf.Clamp(distance * 0.0008f, 0.003f, 0.009f);
    }
}
