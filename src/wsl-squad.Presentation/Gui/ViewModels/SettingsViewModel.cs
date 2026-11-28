using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using WslSquad.Core.Dtos;
using WslSquad.Core.Services;
using WslSquad.Presentation.Gui.Ports;
using WslSquad.Presentation.Localization;
using WslSquad.Presentation.Workflows;

namespace WslSquad.Presentation.Gui.ViewModels;

public sealed record SettingsRow(string Name, string Label);

public sealed record SettingsLanguageRow(string Code, string Label);

public sealed record SettingsPackRow(
    string Name,
    string Family,
    string Description,
    string Label,
    IReadOnlyList<string> Dependents);

public sealed partial class SettingsViewModel : BaseViewModel
{
    private readonly IUiThemeService _ui;
    private readonly IUiLanguageService _languages;
    private readonly IPackCatalogService _catalogue;
    private readonly FleetWorkflow _fleetWorkflow;
    private readonly IDialogService _dialogs;
    private string? _newRoot;

    [ObservableProperty]
    public partial int FontIndex { get; set; }

    [ObservableProperty]
    public partial int SizeIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedColour))]
    [NotifyPropertyChangedFor(nameof(CanDeleteTheme))]
    public partial int ColourIndex { get; set; }

    [ObservableProperty]
    public partial int PackIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedLanguageCode))]
    public partial int LanguageIndex { get; set; }

    [ObservableProperty]
    public partial string LanguageError { get; set; }

    [ObservableProperty]
    public partial bool CanLanguage { get; set; }

    [ObservableProperty]
    public partial string Root { get; set; }

    [ObservableProperty]
    public partial string Variant { get; set; }

    [ObservableProperty]
    public partial string ThemeError { get; set; }

    [ObservableProperty]
    public partial string CatalogueError { get; set; }

    [ObservableProperty]
    public partial string ConfigError { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDeleteTheme))]
    public partial bool CanTheme { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenPackCommand))]
    [NotifyCanExecuteChangedFor(nameof(DuplicatePackCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeletePackCommand))]
    public partial bool CanPack { get; set; }

    public SettingsViewModel(
        IUiThemeService ui,
        IUiLanguageService languages,
        IPackCatalogService catalogue,
        IFleetService fleet,
        IDialogService dialogs)
    {
        _ui = ui;
        _languages = languages;
        _catalogue = catalogue;
        _fleetWorkflow = new FleetWorkflow(fleet);
        _dialogs = dialogs;
        ThemeError = string.Empty;
        CatalogueError = string.Empty;
        ConfigError = string.Empty;
        LanguageError = string.Empty;

        UiThemeSettings theme = ui.GetTheme();
        string variant = string.IsNullOrEmpty(theme.ColourVariant) ? "Dark" : theme.ColourVariant;

        try
        {
            Root = fleet.GetRoot();
        }
        catch (InvalidOperationException)
        {
            Root = string.Empty;
        }

        WslConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".wslconfig");

        List<string> themes = [.. ui.GetColorThemes()];
        List<string> fonts = [.. ui.GetFontChoices()];

        if (!fonts.Contains(theme.FontFamily, StringComparer.Ordinal))
        {
            fonts.Insert(0, theme.FontFamily);
        }

        Fonts = [.. fonts.Select(name => new SettingsRow(name, name))];
        int fontIndex = Math.Max(0, Fonts.FindIndex(row => string.Equals(row.Name, theme.FontFamily, StringComparison.Ordinal)));

        List<int> sizes = [13, 15, 17, 19, 21];

        if (!sizes.Contains(theme.FontSize))
        {
            sizes.Insert(0, theme.FontSize);
        }

        Sizes = [.. sizes.Select(size => new SettingsRow(
            size.ToString(System.Globalization.CultureInfo.InvariantCulture),
            size.ToString(System.Globalization.CultureInfo.InvariantCulture)))];
        int sizeIndex = Math.Max(0, Sizes.FindIndex(row =>
            int.TryParse(row.Name, out int size) && size == theme.FontSize));

        List<string> sets = [];
        if (!themes.Contains(theme.ColourSet, StringComparer.Ordinal))
        {
            sets.Add(theme.ColourSet);
        }

        sets.AddRange(themes);

        Colours = [.. sets.Select(name => new SettingsRow(name, name.Length == 0 ? Localizer.Instance["DefaultOption"] : name))];
        int colourIndex = Math.Max(0, Colours.FindIndex(row =>
            string.Equals(row.Name, theme.ColourSet, StringComparison.Ordinal)));

        IReadOnlyList<WslPackDto> packs;

        try
        {
            packs = catalogue.GetAllPacks();
        }
        catch (InvalidOperationException)
        {
            packs = [];
        }

        Packs = PackRowsOf(packs);
        int packIndex = Packs.Count > 0 ? 0 : -1;

        Languages = LanguageRowsOf(Localizer.Instance.Languages, null);
        int languageIndex = Math.Max(0, Languages.FindIndex(
            language => string.Equals(language.Code, Localizer.Instance.CurrentLanguage, StringComparison.OrdinalIgnoreCase)));

        CloseCommand = new RelayCommand(Close);
        EditRootCommand = new RelayCommand(EditRoot);
        WslConfigCommand = new RelayCommand(WslConfig);
        OpenPackCommand = new RelayCommand(OpenPack, () => CanPack);
        DuplicatePackCommand = new RelayCommand(DuplicatePack, () => CanPack);
        DeletePackCommand = new RelayCommand(DeletePack, () => CanPack);
        UploadFontCommand = new RelayCommand(PickUploadFont);
        UploadThemeCommand = new RelayCommand(PickUploadTheme);
        ExportThemeCommand = new RelayCommand(PickExportTheme);
        DeleteThemeCommand = new RelayCommand<string>(DeleteTheme);
        OpenThemeCommand = new RelayCommand<string>(OpenTheme);
        UploadLanguageCommand = new RelayCommand(PickUploadLanguage);
        ExportLanguageCommand = new RelayCommand(PickExportLanguage);
        DeleteLanguageCommand = new RelayCommand<string>(DeleteLanguage);
        OpenLanguageCommand = new RelayCommand<string>(OpenLanguage);

        Variant = variant;
        FontIndex = fontIndex;
        SizeIndex = sizeIndex;
        ColourIndex = colourIndex;
        PackIndex = packIndex;
        LanguageIndex = languageIndex;
        CanPack = PackIndex >= 0;
        CanTheme = HasRealTheme();
        CanLanguage = Languages.Count > 0;
    }

    public string WslConfigPath { get; }

    public List<SettingsLanguageRow> Languages { get; private set; }

    public List<SettingsRow> Fonts { get; private set; }

    public List<SettingsRow> Sizes { get; private set; }

    public List<SettingsRow> Colours { get; private set; }

    public List<SettingsPackRow> Packs { get; private set; }

    public SettingsDto? Result { get; private set; }

    public IRelayCommand CloseCommand { get; }

    public IRelayCommand EditRootCommand { get; }

    public IRelayCommand WslConfigCommand { get; }

    public IRelayCommand OpenPackCommand { get; }

    public IRelayCommand DuplicatePackCommand { get; }

    public IRelayCommand DeletePackCommand { get; }

    public IRelayCommand UploadFontCommand { get; }

    public IRelayCommand UploadThemeCommand { get; }

    public IRelayCommand ExportThemeCommand { get; }

    public IRelayCommand<string> DeleteThemeCommand { get; }

    public IRelayCommand<string> OpenThemeCommand { get; }

    public IRelayCommand UploadLanguageCommand { get; }

    public IRelayCommand ExportLanguageCommand { get; }

    public IRelayCommand<string> DeleteLanguageCommand { get; }

    public IRelayCommand<string> OpenLanguageCommand { get; }

    public string SelectedLanguageCode =>
        Languages.Count == 0 ? string.Empty : Languages[Math.Clamp(LanguageIndex, 0, Languages.Count - 1)].Code;

    public string SelectedFont => Fonts.Count == 0 ? string.Empty : Fonts[Math.Clamp(FontIndex, 0, Fonts.Count - 1)].Name;

    public int SelectedSize =>
        Sizes.Count == 0 ? 17 : int.Parse(Sizes[Math.Clamp(SizeIndex, 0, Sizes.Count - 1)].Name, System.Globalization.CultureInfo.InvariantCulture);

    public string SelectedColour => Colours.Count == 0 ? string.Empty : Colours[Math.Clamp(ColourIndex, 0, Colours.Count - 1)].Name;

    public bool CanDeleteTheme => CanTheme && !_ui.IsBuiltInTheme(SelectedColour);

    partial void OnFontIndexChanged(int value)
    {
        Preview();
    }

    partial void OnSizeIndexChanged(int value)
    {
        Preview();
    }

    partial void OnColourIndexChanged(int value)
    {
        CanTheme = HasRealTheme();
        Preview();
    }

    partial void OnVariantChanged(string value)
    {
        Preview();
    }

    partial void OnPackIndexChanged(int value)
    {
        CanPack = value >= 0;
    }

    partial void OnLanguageIndexChanged(int value)
    {
        CanLanguage = value >= 0 && value < Languages.Count;

        if (value >= 0 && value < Languages.Count)
        {
            Localizer.Instance.SetLanguage(Languages[value].Code);
        }
    }

    public void WslConfig()
    {
        WorkflowResult<WslConfigResponseDto> result = _fleetWorkflow.OpenWslConfig();
        ConfigError = result.Status == WorkflowStatus.Success
            ? string.Empty
            : Localizer.Instance.Format("FileDidNotOpen", result.Message);
    }

    public void EditRoot()
    {
        string? chosen = _dialogs.ShowRootMove(Root);

        if (chosen is null)
        {
            return;
        }

        _newRoot = chosen;
        Root = chosen;
        Close();
    }

    private void Close()
    {
        Result = new SettingsDto(
            new SettingsAppearanceDto
            {
                Font = SelectedFont,
                FontSize = SelectedSize,
                ColourScheme = SelectedColour,
                Variant = Variant,
            },
            _newRoot);
        RequestClose();
    }
}
