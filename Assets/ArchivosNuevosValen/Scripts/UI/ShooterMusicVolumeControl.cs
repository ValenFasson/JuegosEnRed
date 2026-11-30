using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

namespace Shooter.UI
{
    /// <summary>Creates the local soundtrack volume slider inside the pause menu.</summary>
    public sealed class ShooterMusicVolumeControl : MonoBehaviour
    {
        private static Sprite runtimeSprite;

        public void Initialize(Transform pauseContent)
        {
            if (pauseContent == null || pauseContent.Find("MusicVolumeControl") != null)
                return;

            TMP_Text sampleText = pauseContent.GetComponentInChildren<TMP_Text>(true);
            GameObject control = new GameObject(
                "MusicVolumeControl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform controlRect = control.GetComponent<RectTransform>();
            controlRect.SetParent(pauseContent, false);
            controlRect.anchorMin = controlRect.anchorMax = new Vector2(0.5f, 0.5f);
            controlRect.pivot = new Vector2(0.5f, 0.5f);
            controlRect.anchoredPosition = new Vector2(0f, -145f);
            controlRect.sizeDelta = new Vector2(520f, 100f);

            Image background = control.GetComponent<Image>();
            background.sprite = GetRuntimeSprite();
            background.color = new Color(0.035f, 0.055f, 0.075f, 0.92f);
            background.raycastTarget = false;

            TMP_Text title = CreateText(
                "MusicVolumeLabel", control.transform, sampleText,
                new Vector2(-115f, 25f), new Vector2(300f, 34f), 24f);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            LocalizeTitle(title);

            TMP_Text valueLabel = CreateText(
                "MusicVolumeValue", control.transform, sampleText,
                new Vector2(205f, 25f), new Vector2(70f, 34f), 22f);
            valueLabel.alignment = TextAlignmentOptions.MidlineRight;

            Slider slider = CreateSlider(control.transform);
            slider.SetValueWithoutNotify(ShooterBackgroundMusic.UserVolume);
            UpdateValueLabel(valueLabel, slider.value);
            slider.onValueChanged.AddListener(ShooterBackgroundMusic.SetUserVolume);
            slider.onValueChanged.AddListener(value => UpdateValueLabel(valueLabel, value));
        }

        private static TMP_Text CreateText(
            string objectName, Transform parent, TMP_Text sample,
            Vector2 position, Vector2 size, float fontSize)
        {
            GameObject textObject = new GameObject(
                objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
            text.font = sample != null ? sample.font : TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private static Slider CreateSlider(Transform parent)
        {
            GameObject sliderObject = new GameObject(
                "MusicVolumeSlider", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Slider));
            RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
            sliderRect.SetParent(parent, false);
            sliderRect.anchorMin = sliderRect.anchorMax = new Vector2(0.5f, 0.5f);
            sliderRect.pivot = new Vector2(0.5f, 0.5f);
            sliderRect.anchoredPosition = new Vector2(0f, -22f);
            sliderRect.sizeDelta = new Vector2(440f, 22f);

            Image track = sliderObject.GetComponent<Image>();
            track.sprite = GetRuntimeSprite();
            track.color = new Color(0.18f, 0.22f, 0.26f, 1f);
            track.raycastTarget = true;

            RectTransform fillArea = CreateRect(
                "Fill Area", sliderRect, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Vector2.zero);
            RectTransform fillRect = CreateRect(
                "Fill", fillArea, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Vector2.zero);
            Image fill = fillRect.gameObject.AddComponent<Image>();
            fill.sprite = GetRuntimeSprite();
            fill.color = new Color(0.72f, 0.12f, 0.1f, 1f);
            fill.raycastTarget = false;

            RectTransform handleArea = CreateRect(
                "Handle Slide Area", sliderRect, Vector2.zero, Vector2.one,
                new Vector2(12f, 0f), new Vector2(-12f, 0f), Vector2.zero);
            RectTransform handleRect = CreateRect(
                "Handle", handleArea, new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero,
                new Vector2(28f, 28f));
            Image handle = handleRect.gameObject.AddComponent<Image>();
            handle.sprite = GetRuntimeSprite();
            handle.color = new Color(0.95f, 0.92f, 0.86f, 1f);

            Slider slider = sliderObject.GetComponent<Slider>();
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            return slider;
        }

        private static RectTransform CreateRect(
            string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax, Vector2 size)
        {
            GameObject rectObject = new GameObject(objectName, typeof(RectTransform));
            RectTransform rect = rectObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            rect.sizeDelta = size;
            return rect;
        }

        private static void LocalizeTitle(TMP_Text title)
        {
            LocalizeStringEvent localized = title.gameObject.AddComponent<LocalizeStringEvent>();
            localized.OnUpdateString.AddListener(value => title.text = value);
            localized.StringReference = new LocalizedString("UI", "MusicVolume");
        }

        private static void UpdateValueLabel(TMP_Text label, float value)
        {
            label.text = Mathf.RoundToInt(value * 100f) + "%";
        }

        private static Sprite GetRuntimeSprite()
        {
            if (runtimeSprite == null)
            {
                runtimeSprite = Sprite.Create(
                    Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f),
                    new Vector2(0.5f, 0.5f));
            }

            return runtimeSprite;
        }
    }
}
