using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Shooter.Flow
{
    [DisallowMultipleComponent]
    public sealed class SceneLoadingOverlay : MonoBehaviour
    {
        private GameObject overlay;

        public static bool IsVisible { get; private set; }

        private void Awake()
        {
            overlay = new GameObject("LoadingOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            overlay.transform.SetParent(transform, false);

            Canvas canvas = overlay.GetComponent<Canvas>();

            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;

            CanvasScaler scaler = overlay.GetComponent<CanvasScaler>();

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            GameObject background = new GameObject("Background", typeof(RectTransform), typeof(Image));

            background.transform.SetParent(overlay.transform, false);

            Stretch(background.GetComponent<RectTransform>());

            background.GetComponent<Image>().color = Color.black;

            GameObject label = new GameObject("LoadingText", typeof(RectTransform), typeof(TextMeshProUGUI));

            label.transform.SetParent(background.transform, false);

            Stretch(label.GetComponent<RectTransform>());

            TextMeshProUGUI text = label.GetComponent<TextMeshProUGUI>();

            text.text = "Cargando...";
            text.fontSize = 48f;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;

            SetVisible(false);
        }

        public void SetVisible(bool visible)
        {
            if (overlay == null)
            {
                return;
            }

            IsVisible = visible;

            if (overlay.activeSelf != visible)
            {
                overlay.SetActive(visible);
            }
        }

        private void OnDestroy()
        {
            if (overlay != null && overlay.activeSelf)
            {
                IsVisible = false;
            }
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;

            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
