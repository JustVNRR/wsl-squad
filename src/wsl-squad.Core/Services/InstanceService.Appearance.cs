using WslSquad.Core.Dtos;
using WslSquad.Core.Entities;
using WslSquad.Core.Exceptions;
using WslSquad.Core.Repositories;

namespace WslSquad.Core.Services;

public sealed partial class InstanceService
{
    public IReadOnlyList<string> GetFonts()
    {
        List<string> names = [];

        foreach (string name in _configRepository.GetPromptFontNames())
        {
            if (!names.Contains(name))
            {
                names.Add(name);
            }
        }

        foreach (TerminalFont font in _terminalRepository.GetTerminalFonts())
        {
            if (!names.Contains(font.Name))
            {
                names.Add(font.Name);
            }
        }

        return names;
    }

    public IReadOnlyList<WslIconPairDto> GetIconPairs()
    {
        List<WslIconPairDto> rows = [];

        foreach (WslIconPairDto pair in _terminalRepository.GetIconPairs())
        {
            rows.Add(new WslIconPairDto
            {
                Name = pair.Name,
                Top = pair.Top,
                Bottom = pair.Bottom,
                TextColor = pair.TextColor,
            });
        }

        return rows;
    }

    public GetAppearanceResponseDto GetAppearance(string instanceName)
    {
        WslTheme theme = _terminalRepository.GetAppearance(instanceName);
        WslTheme? storedTheme = _instanceRepository.GetInstance(instanceName).Theme;

        if (storedTheme?.Icon is { Text.Length: > 0 } drawing)
        {
            theme.SetIcon(drawing);
        }

        if (_instanceRepository.HasIcon(instanceName))
        {
            theme.IconPath = _instanceRepository.GetIconPath(instanceName);
        }

        return _instanceMapper.ToAppearanceResponse(theme);
    }

    public SetAppearanceResponseDto SetAppearance(SetAppearanceDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string name = dto.InstanceName ?? string.Empty;
        WslInstance model = _instanceRepository.GetInstance(name);
        WslTheme theme = _terminalRepository.GetAppearance(name);
        WslTheme? storedTheme = model.Theme;

        if (storedTheme?.Icon is { Text.Length: > 0 } storedIcon)
        {
            theme.SetIcon(storedIcon);
        }

        if (_instanceRepository.HasIcon(name))
        {
            theme.IconPath = _instanceRepository.GetIconPath(name);
        }

        List<AppearanceChangeDto> changes = [];
        bool rewriteProfile = false;

        if (!string.IsNullOrEmpty(dto.Font))
        {
            theme.FontName = dto.Font;
            changes.Add(new AppearanceChangeDto(AppearanceChangeKind.Font, dto.Font));
            rewriteProfile = true;
        }

        if (!string.IsNullOrEmpty(dto.ColourScheme))
        {
            theme.ColorScheme = dto.ColourScheme;
            changes.Add(new AppearanceChangeDto(AppearanceChangeKind.ColourScheme, dto.ColourScheme));
            rewriteProfile = true;
        }

        if (!string.IsNullOrEmpty(dto.IconImage))
        {
            _instanceRepository.SaveIcon(name, dto.IconImage);
            theme.SetIcon(null);
            theme.IconPath = _instanceRepository.GetIconPath(name);
            changes.Add(new AppearanceChangeDto(AppearanceChangeKind.IconImage));
            rewriteProfile = true;
        }
        else if (dto.Icon is not null)
        {
            string iconPath = _instanceRepository.GetIconPath(name);
            theme.SetIcon(_terminalRepository.DrawIcon(name, iconPath, _instanceMapper.ToDrawing(dto.Icon)));
            theme.IconPath = iconPath;
            changes.Add(new AppearanceChangeDto(AppearanceChangeKind.Icon));
            rewriteProfile = true;
        }

        if (!rewriteProfile)
        {
            return new SetAppearanceResponseDto { InstanceName = name, Changes = changes };
        }

        string profileGuid = _terminalRepository.GetProfileGuid(name);

        if (profileGuid.Length == 0)
        {
            throw new WslSquadException(WslSquadErrorCode.TerminalProfileMissing, name);
        }

        _terminalRepository.SaveFragment(name, profileGuid, theme);
        model.Theme = theme;
        _instanceRepository.SaveInstance(model, string.Empty);
        _terminalRepository.TouchSettings();

        return new SetAppearanceResponseDto { InstanceName = name, Changes = changes };
    }

    public IReadOnlyList<WslColorSchemeDto> GetColorSchemes()
    {
        return _terminalRepository.GetColorSchemes();
    }

    private List<BuildNoticeDto> ApplyLook(string name, WslInstance instance)
    {
        List<BuildNoticeDto> warnings = [];
        WslTheme theme = instance.Theme ?? WslTheme.Default();

        if (!_terminalRepository.IsFontInstalled(theme.FontName ?? string.Empty))
        {
            try
            {
                _terminalRepository.InstallFont(theme.FontName ?? string.Empty, null);
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException or PlatformNotSupportedException)
            {
                warnings.Add(new BuildNoticeDto(BuildNoticeKind.FontInstallFailed, theme.FontName, exception.Message));
            }
        }

        string iconPath = _instanceRepository.GetIconPath(name);
        bool iconDrawn = false;

        try
        {
            theme.SetIcon(_terminalRepository.DrawIcon(name, iconPath, null));
            iconDrawn = true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            TryDeleteFile(iconPath);
            warnings.Add(new BuildNoticeDto(BuildNoticeKind.NoIconGenerated, null, exception.Message));
        }

        WslGuids fragments = _terminalRepository.GetWslGuids(name);

        if (fragments.Guids.Count > 0)
        {
            PruneReport ghosts = _terminalRepository.PruneGhostEntries(name, fragments.Guids);

            foreach (string path in ghosts.Unreadable)
            {
                warnings.Add(new BuildNoticeDto(BuildNoticeKind.GhostEntriesNotPruned, path));
            }
        }

        _terminalRepository.RemoveStaleFragments(fragments.Guids);

        if (!string.IsNullOrEmpty(fragments.ProfileGuid))
        {
            theme.IconPath = iconDrawn ? iconPath : string.Empty;
            _terminalRepository.SaveFragment(name, fragments.ProfileGuid, theme);
        }
        else
        {
            warnings.Add(new BuildNoticeDto(BuildNoticeKind.NoWslFragment, name));
        }

        instance.Theme = theme;
        _instanceRepository.SaveInstance(instance, string.Empty);
        _terminalRepository.TouchSettings();

        return warnings;
    }
}
