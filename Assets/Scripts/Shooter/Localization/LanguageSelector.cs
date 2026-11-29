
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

public sealed class LanguageSelector : MonoBehaviour
{
    [SerializeField] private TMP_Dropdown dropdown;

    private List<Locale> locales;

    private IEnumerator Start()
    {
        dropdown.interactable = false;

        yield return LocalizationSettings.InitializationOperation;

        if (LocalizationSettings.InitializationOperation.Status != AsyncOperationStatus.Succeeded)
        {
            Debug.LogError("[Localization] Initialization failed.");
            yield break;
        }

        locales = LocalizationSettings.AvailableLocales.Locales;

        List<string> options = new();

        foreach (Locale locale in locales)
        {
            options.Add(locale.LocaleName);
        }

        dropdown.ClearOptions();
        dropdown.AddOptions(options);

        UpdateSelection(LocalizationSettings.SelectedLocale);

        dropdown.onValueChanged.AddListener(ChangeLanguage);
        LocalizationSettings.SelectedLocaleChanged += UpdateSelection;

        dropdown.interactable = locales.Count > 0;
    }

    private void ChangeLanguage(int index)
    {
        if (index < 0 || index >= locales.Count)
        {
            return;
        }

        LocalizationSettings.SelectedLocale = locales[index];
    }

    private void UpdateSelection(Locale locale)
    {
        int index = locales.IndexOf(locale);

        if (index >= 0)
        {
            dropdown.SetValueWithoutNotify(index);
        }
    }

    private void OnDestroy()
    {
        dropdown.onValueChanged.RemoveListener(ChangeLanguage);
        LocalizationSettings.SelectedLocaleChanged -= UpdateSelection;
    }
}
