using System.ComponentModel;

using WslSquad.Core.Dtos;
using WslSquad.Presentation.Localization;

namespace WslSquad.Presentation.Gui.ViewModels;

public sealed partial class SettingsViewModel
{
    public void OpenPack()
    {
        SettingsPackRow? row = SelectedPack();

        if (row is null)
        {
            return;
        }

        CatalogueError = string.Empty;

        try
        {
            _catalogue.OpenPackFolder(row.Name);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            CatalogueError = Localizer.Instance.Format("FolderDidNotOpen", exception.ToMessage());
        }
    }

    public void DuplicatePack()
    {
        SettingsPackRow? row = SelectedPack();

        if (row is null)
        {
            return;
        }

        (string Name, string Description)? answer = _dialogs.ShowPackDuplicate(
            row.Name,
            row.Description,
            [.. Packs.Select(pack => pack.Name)]);

        if (answer is not { } duplicate)
        {
            return;
        }

        try
        {
            _catalogue.CreatePack(new CreatePackDto
            {
                SourceName = row.Name,
                NewName = duplicate.Name,
                Description = duplicate.Description,
            });
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            CatalogueError = Localizer.Instance.Format("PackNotDuplicated", exception.ToMessage());

            return;
        }

        RefreshPacks(duplicate.Name);
    }

    public void DeletePack()
    {
        SettingsPackRow? row = SelectedPack();

        if (row is null)
        {
            return;
        }

        string question = Localizer.Instance.Format("ConfirmRemovePack", row.Name);
        string danger = string.Empty;

        if (row.Dependents.Count > 0)
        {
            question += "\n\n" + Localizer.Instance["PackDependentsIntro"];
            question += "\n" + string.Join(
                "\n",
                row.Dependents.Select(dependent => $"- {dependent}"));
            danger = Localizer.Instance["PackDependentsDanger"];
        }

        if (!_dialogs.Confirm(Localizer.Instance["RemovePackTitle"], question, danger))
        {
            return;
        }

        try
        {
            _catalogue.DeletePack(row.Name);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CatalogueError = Localizer.Instance.Format("PackNotRemoved", exception.ToMessage());

            return;
        }

        RefreshPacks(null);
    }

    public SettingsPackRow? SelectedPack()
    {
        return PackIndex >= 0 && PackIndex < Packs.Count ? Packs[PackIndex] : null;
    }

    private void RefreshPacks(string? select)
    {
        IReadOnlyList<WslPackDto> refreshed;

        try
        {
            refreshed = _catalogue.GetAllPacks();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        Packs = PackRowsOf(refreshed);
        OnPropertyChanged(nameof(Packs));
        PackIndex = Packs.Count > 0 ? 0 : -1;

        if (!string.IsNullOrEmpty(select))
        {
            int index = Packs.FindIndex(row => row.Name == select);

            if (index >= 0)
            {
                PackIndex = index;
            }
        }

        CanPack = PackIndex >= 0;
    }

    private static List<SettingsPackRow> PackRowsOf(IReadOnlyList<WslPackDto> packs)
    {
        return
        [
            .. packs
                .OrderBy(pack => pack.Name, StringComparer.Ordinal)
                .Select(pack => new SettingsPackRow(
                    pack.Name ?? string.Empty,
                    pack.Family ?? string.Empty,
                    pack.Description ?? string.Empty,
                    $"{pack.Name} ({pack.Family})",
                    [.. pack.Dependents])),
        ];
    }
}
