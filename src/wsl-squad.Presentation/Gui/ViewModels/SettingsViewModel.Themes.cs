using System.ComponentModel;

using WslSquad.Presentation.Gui.Ports;
using WslSquad.Presentation.Localization;

namespace WslSquad.Presentation.Gui.ViewModels;

public sealed partial class SettingsViewModel
{
    public bool HasRealTheme()
    {
        return SelectedColour.Length > 0;
    }

    public void Preview()
    {
        _ui.Preview(new UiThemeSettings
        {
            FontFamily = SelectedFont,
            FontSize = SelectedSize,
            ColourSet = SelectedColour,
            ColourVariant = Variant,
        });
    }

    public bool HasTheme(string name)
    {
        return Colours.Exists(row => row.Name == name);
    }

    private void PickUploadFont()
    {
        string? source = _dialogs.PickOpenFile(
            Localizer.Instance["FileDialogFont"],
            Localizer.Instance["FileFilterFonts"]);

        if (source is not null)
        {
            UploadFont(source);
        }
    }

    public string? UploadFont(string source)
    {
        ThemeError = string.Empty;
        string? family;

        try
        {
            family = _ui.UploadFont(source);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            ThemeError = Localizer.Instance.Format("ThemeUploadFailed", exception.ToMessage());

            return null;
        }

        if (family is null)
        {
            return null;
        }

        List<SettingsRow> fonts = [.. Fonts, new SettingsRow(family, $"{family}{Localizer.Instance["JustUploadedSuffix"]}")];
        Fonts = fonts;
        OnPropertyChanged(nameof(Fonts));
        FontIndex = fonts.Count - 1;

        return family;
    }

    private void PickUploadTheme()
    {
        string? source = _dialogs.PickOpenFile(
            Localizer.Instance["FileDialogTheme"],
            Localizer.Instance["FileFilterThemes"]);

        if (source is not null)
        {
            UploadTheme(source);
        }
    }

    public void UploadTheme(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return;
        }

        string name = Path.GetFileNameWithoutExtension(source);

        if (HasTheme(name) &&
            !_dialogs.Confirm(
                Localizer.Instance["ReplaceThemeTitle"],
                Localizer.Instance.Format("ConfirmReplaceTheme", name)))
        {
            return;
        }

        ThemeError = string.Empty;

        try
        {
            string uploaded = _ui.UploadTheme(source);
            AddColour(uploaded);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            ThemeError = Localizer.Instance.Format("ThemeUploadFailed", exception.ToMessage());
        }
    }

    private void PickExportTheme()
    {
        string name = SelectedColour;

        if (name.Length == 0)
        {
            return;
        }

        string proposed = _ui.ThemeFileFor(name);
        string? target = _dialogs.PickSaveFile(
            Localizer.Instance.Format("FileDialogSave", proposed), proposed);

        if (target is null)
        {
            return;
        }

        ThemeError = string.Empty;

        try
        {
            _ui.ExportTheme(_ui.ThemePathFor(name), target);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            ThemeError = exception.ToMessage();
        }
    }

    public void DeleteTheme(string? name)
    {
        if (string.IsNullOrEmpty(name) ||
            _ui.IsBuiltInTheme(name) ||
            !_dialogs.Confirm(
                Localizer.Instance["DeleteThemeTitle"],
                Localizer.Instance.Format("ConfirmDeleteTheme", name)))
        {
            return;
        }

        ThemeError = string.Empty;

        try
        {
            _ui.DeleteTheme(name);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            ThemeError = exception.ToMessage();

            return;
        }

        List<SettingsRow> kept = [.. Colours.Where(row => row.Name != name)];
        int next = kept.Count > 0 ? Math.Min(ColourIndex, kept.Count - 1) : 0;

        Colours = kept;
        OnPropertyChanged(nameof(Colours));
        ColourIndex = next;
        OnPropertyChanged(nameof(SelectedColour));
        CanTheme = HasRealTheme();
        OnPropertyChanged(nameof(CanDeleteTheme));
        Preview();
    }

    public void OpenTheme(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        ThemeError = string.Empty;

        try
        {
            _ui.OpenTheme(name);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            ThemeError = Localizer.Instance.Format("FileDidNotOpen", exception.ToMessage());
        }
    }

    private void AddColour(string name)
    {
        SettingsRow? existing = Colours.Find(row => row.Name == name);

        if (existing is not null)
        {
            ColourIndex = Colours.IndexOf(existing);

            return;
        }

        List<SettingsRow> rows =
        [
            .. Colours,
            new SettingsRow(name, $"{name}{Localizer.Instance["JustUploadedSuffix"]}"),
        ];
        Colours = rows;
        OnPropertyChanged(nameof(Colours));
        ColourIndex = rows.Count - 1;
        OnPropertyChanged(nameof(SelectedColour));
        CanTheme = HasRealTheme();
        OnPropertyChanged(nameof(CanDeleteTheme));
    }
}
