using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;

namespace Shooter.Flow
{
    [DisallowMultipleComponent]
    public sealed class SceneLoadingOverlay : MonoBehaviour
    {
        private GameObject overlay;
        private Canvas canvas;
        private Image backgroundImage;
        private GameObject loadingLabel;

        public static bool IsVisible { get; private set; }

        private void Awake()
        {
            overlay = new GameObject("LoadingOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            overlay.transform.SetParent(transform, false);

            canvas = overlay.GetComponent<Canvas>();

            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;

            CanvasScaler scaler = overlay.GetComponent<CanvasScaler>();

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            GameObject background = new GameObject("Background", typeof(RectTransform), typeof(Image));

            background.transform.SetParent(overlay.transform, false);

            Stretch(background.GetComponent<RectTransform>());

            backgroundImage = background.GetComponent<Image>();
            backgroundImage.color = Color.black;

            GameObject label = new GameObject("LoadingText", typeof(RectTransform), typeof(TextMeshProUGUI));

            loadingLabel = label;

            label.transform.SetParent(background.transform, false);

            Stretch(label.GetComponent<RectTransform>());

            TextMeshProUGUI text = label.GetComponent<TextMeshProUGUI>();

            text.fontSize = 48f;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;

            LocalizeStringEvent localizedText = label.AddComponent<LocalizeStringEvent>();

            localizedText.StringReference = new LocalizedString("UI", "Loading");
            localizedText.OnUpdateString.AddListener(value =>
            {
                text.text = value;
            });

            SetVisible(false);
        }

        public void SetVisible(bool visible)
        {
            if (overlay == null)
            {
                return;
            }

            IsVisible = visible;

            if (visible)
            {
                canvas.sortingOrder = short.MaxValue;
                backgroundImage.color = Color.black;
                backgroundImage.raycastTarget = true;
                loadingLabel.SetActive(true);
            }

            if (overlay.activeSelf != visible)
            {
                overlay.SetActive(visible);
            }
        }

        public void SetFade(float alpha)
        {
            if (overlay == null)
            {
                return;
            }

            alpha = Mathf.Clamp01(alpha);

            if (alpha <= 0f)
            {
                SetVisible(false);

                return;
            }

            IsVisible = false;

            canvas.sortingOrder = -1;
            backgroundImage.color = new Color(0f, 0f, 0f, alpha);
            backgroundImage.raycastTarget = false;

            loadingLabel.SetActive(false);

            if (!overlay.activeSelf)
            {
                overlay.SetActive(true);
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
