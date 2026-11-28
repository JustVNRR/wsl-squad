using System.ComponentModel;

using WslSquad.Presentation.Localization;

namespace WslSquad.Presentation.Gui.ViewModels;

public sealed partial class SettingsViewModel
{
    private void PickUploadLanguage()
    {
        string? source = _dialogs.PickOpenFile(
            Localizer.Instance["FileDialogLanguage"],
            Localizer.Instance["FileFilterLanguages"]);

        if (source is not null)
        {
            UploadLanguage(source);
        }
    }

    public void UploadLanguage(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return;
        }

        LanguageError = string.Empty;
        string? code = _languages.LanguageCodeFor(source);

        if (code is null)
        {
            LanguageError = Localizer.Instance["ErrorNotALanguage"];

            return;
        }

        if (HasLanguage(code) &&
            !_dialogs.Confirm(
                Localizer.Instance["ReplaceLanguageTitle"],
                Localizer.Instance.Format("ConfirmReplaceLanguage", code)))
        {
            return;
        }

        try
        {
            string uploaded = _languages.UploadLanguage(source);
            RefreshLanguages(uploaded);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            LanguageError = Localizer.Instance.Format("LanguageUploadFailed", exception.ToMessage());
        }
    }

    private void PickExportLanguage()
    {
        string code = SelectedLanguageCode;

        if (code.Length == 0)
        {
            return;
        }

        string proposed = _languages.LanguageFileFor(code);
        string? target = _dialogs.PickSaveFile(
            Localizer.Instance.Format("FileDialogSave", proposed),
            proposed);

        if (target is null)
        {
            return;
        }

        LanguageError = string.Empty;

        try
        {
            _languages.ExportLanguage(code, target);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            LanguageError = Localizer.Instance.Format("LanguageExportFailed", exception.ToMessage());
        }
    }

    public void DeleteLanguage(string? code)
    {
        if (string.IsNullOrEmpty(code) ||
            !_dialogs.Confirm(
                Localizer.Instance["DeleteLanguageTitle"],
                Localizer.Instance.Format("ConfirmDeleteLanguage", code)))
        {
            return;
        }

        LanguageError = string.Empty;
        bool wasCurrent = string.Equals(
            code,
            Localizer.Instance.CurrentLanguage,
            StringComparison.OrdinalIgnoreCase);

        try
        {
            _languages.DeleteLanguage(code);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            LanguageError = Localizer.Instance.Format("LanguageDeleteFailed", exception.ToMessage());

            return;
        }

        Languages = [.. Languages.Where(row =>
            !string.Equals(row.Code, code, StringComparison.OrdinalIgnoreCase))];
        OnPropertyChanged(nameof(Languages));

        if (wasCurrent &&
            string.Equals(code, Localizer.Instance.CurrentLanguage, StringComparison.OrdinalIgnoreCase))
        {
            Localizer.Instance.SetLanguage(
                Languages.Count > 0 ? Languages[0].Code : Localizer.English);
        }

        int index = Languages.FindIndex(row =>
            string.Equals(row.Code, Localizer.Instance.CurrentLanguage, StringComparison.OrdinalIgnoreCase));

        LanguageIndex = index;
        OnPropertyChanged(nameof(SelectedLanguageCode));
        CanLanguage = index >= 0;
    }

    public void OpenLanguage(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return;
        }

        LanguageError = string.Empty;

        try
        {
            _languages.OpenLanguage(code);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            LanguageError = Localizer.Instance.Format("FileDidNotOpen", exception.ToMessage());
        }
    }

    public bool HasLanguage(string code)
    {
        return Languages.Exists(row => string.Equals(row.Code, code, StringComparison.OrdinalIgnoreCase));
    }

    private void RefreshLanguages(string? uploadedCode)
    {
        Languages = LanguageRowsOf(Localizer.Instance.Languages, uploadedCode);
        OnPropertyChanged(nameof(Languages));

        int index = uploadedCode is null
            ? -1
            : Languages.FindIndex(row =>
                string.Equals(row.Code, uploadedCode, StringComparison.OrdinalIgnoreCase));

        if (index < 0)
        {
            index = Languages.FindIndex(row =>
                string.Equals(row.Code, Localizer.Instance.CurrentLanguage, StringComparison.OrdinalIgnoreCase));
        }

        LanguageIndex = Math.Max(0, index);
        OnPropertyChanged(nameof(SelectedLanguageCode));
        CanLanguage = Languages.Count > 0;
    }

    private static List<SettingsLanguageRow> LanguageRowsOf(
        IReadOnlyList<UiLanguage> languages,
        string? uploadedCode)
    {
        return
        [
            .. languages.Select(language => new SettingsLanguageRow(
                language.Code,
                string.Equals(language.Code, uploadedCode, StringComparison.OrdinalIgnoreCase)
                    ? $"{language.DisplayName}{Localizer.Instance["JustUploadedSuffix"]}"
                    : language.DisplayName)),
        ];
    }
}
