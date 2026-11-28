using System.Diagnostics;

using WslSquad.Core.Dtos;
using WslSquad.Core.Entities;
using WslSquad.Core.Exceptions;
using WslSquad.Core.Infrastructure;
using WslSquad.Core.Repositories;

namespace WslSquad.Core.Services;

public sealed partial class InstanceService
{
    public IReadOnlyList<WslBuildSourceDto> GetRecipes()
    {
        return [.. FormatSourceRows(_configRepository.GetRecipes())];
    }

    public string? GetSavedRecipeImage(string recipeName)
    {
        string path = _dockerRepository.GetSavedImagePath(recipeName);

        return File.Exists(path) ? path : null;
    }

    public void DeleteSavedRecipeImage(string recipeName)
    {
        _dockerRepository.DeleteSavedImage(recipeName);
    }

    public WslBuildSourceDto CreateRecipe(NewRecipeDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string target = _configRepository.CreateRecipe((dto.Name ?? string.Empty).Trim());
        SourceRow row = new(
            Path.GetFileName(target),
            target);

        return FormatSourceRows([row])[0];
    }

    public WslBuildSourceDto DuplicateRecipe(DuplicateRecipeDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string target = _configRepository.DuplicateRecipe(
            dto.SourcePath ?? string.Empty,
            (dto.NewName ?? string.Empty).Trim());
        SourceRow row = new(
            Path.GetFileName(target),
            target);

        return FormatSourceRows([row])[0];
    }

    public void DeleteRecipe(string path)
    {
        _configRepository.RemoveRecipe(path);
    }

    public void OpenInEditor(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(ResolveCodeExecutable())
            {
                ArgumentList = { path },
                UseShellExecute = true,
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
    }

    private static string ResolveCodeExecutable()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        foreach (string root in new[] { localAppData, programFiles })
        {
            if (root.Length == 0)
            {
                continue;
            }

            string candidate = Path.Combine(root, "Microsoft VS Code", "bin", "code.cmd");

            if (File.Exists(candidate))
            {
                return candidate;
            }

            string userCandidate = Path.Combine(root, "Programs", "Microsoft VS Code", "bin", "code.cmd");

            if (File.Exists(userCandidate))
            {
                return userCandidate;
            }
        }

        return "code";
    }

    public BuildResponseDto Build(BuildDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string name = dto.Name ?? string.Empty;

        foreach (WslInstance distro in _wslRepository.GetAllDistros())
        {
            if (string.Equals(distro.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new WslSquadException(WslSquadErrorCode.InstanceAlreadyExists, name);
            }
        }

        if (_instanceRepository.IsFolderOccupied(name))
        {
            throw new WslSquadException(
                WslSquadErrorCode.InstallFolderNotEmpty,
                _instanceRepository.GetFolder(name));
        }

        if (!StartDocker())
        {
            throw new WslSquadException(WslSquadErrorCode.DockerUnavailable);
        }

        string tag = $"wsl-squad:{name}";
        string recipeName = dto.RecipeName ?? string.Empty;
        string imageRef;
        bool builtImage = false;
        using AttachedConsoleScope console = new(dto.Interactive);

        if (dto.UseSavedImage)
        {
            string savedPath = _dockerRepository.GetSavedImagePath(recipeName);

            if (!File.Exists(savedPath))
            {
                throw new WslSquadException(WslSquadErrorCode.InvalidBuildSource, savedPath);
            }

            imageRef = _dockerRepository.Load(savedPath, dto.Interactive);
        }
        else
        {
            string dockerfile = dto.BuildPath ?? string.Empty;

            if (!File.Exists(dockerfile))
            {
                throw new WslSquadException(WslSquadErrorCode.InvalidBuildSource, dto.Context);
            }

            _dockerRepository.Build(tag, dockerfile, dto.Context ?? string.Empty, dto.Interactive);
            builtImage = true;
            imageRef = tag;
        }

        string installPath = _instanceRepository.GetFolder(name);
        string tarPath = Path.Combine(Path.GetDirectoryName(installPath) ?? string.Empty, $"{name}-rootfs.tar");
        List<BuildNoticeDto> warnings = [];

        try
        {
            try
            {
                _dockerRepository.ExportRootfs(imageRef, tarPath, dto.Interactive);

                if (!Directory.Exists(installPath))
                {
                    Directory.CreateDirectory(installPath);
                }

                _wslRepository.Import(name, installPath, tarPath, dto.Interactive);
            }
            catch
            {
                if (Directory.Exists(installPath))
                {
                    Directory.Delete(installPath, recursive: true);
                }

                throw;
            }
            finally
            {
                TryDeleteFile(tarPath);
            }

            _instanceRepository.WriteMarker(name, "build");

            WslInstance instance = new()
            {
                Name = name,
                Family = _wslRepository.GetFamily(name) ?? string.Empty,
                Theme = WslTheme.Default(),
            };

            try
            {
                _instanceRepository.SaveInstance(instance, string.Empty);
            }
            catch (Exception exception)
            {
                try
                {
                    _wslRepository.Unregister(name);
                }
                catch (Exception unregisterException) when (
                    unregisterException is InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning($"[InstanceService] Could not unregister '{name}' after the instance file failed: {unregisterException.Message}");
                }

                try
                {
                    if (Directory.Exists(installPath))
                    {
                        Directory.Delete(installPath, recursive: true);
                    }
                }
                catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning($"[InstanceService] Could not remove '{installPath}' after the instance file failed: {cleanupException.Message}");
                }

                throw new WslSquadException(
                    WslSquadErrorCode.InstanceWriteFailed,
                    name,
                    exception.Message,
                    exception);
            }

            try
            {
                warnings.AddRange(ApplyLook(name, instance));
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                warnings.Add(new BuildNoticeDto(BuildNoticeKind.LookFailed, name, exception.Message));
            }

            if (!dto.UseSavedImage && dto.KeepImage)
            {
                string savePath = _dockerRepository.GetSavedImagePath(recipeName);

                if (!_dockerRepository.SaveImage(tag, savePath))
                {
                    warnings.Add(new BuildNoticeDto(BuildNoticeKind.ImageSaveFailed, savePath));
                }
            }
        }
        finally
        {
            if (builtImage)
            {
                _dockerRepository.RemoveImage(tag);
            }
        }

        WslRecipeStatus status = WslRecipeStatus.Ok;

        if (warnings.Count > 0)
        {
            status = WslRecipeStatus.Warning;
        }

        return new BuildResponseDto
        {
            InstanceName = name,
            Status = status,
            Notices = warnings,
        };
    }

    private bool StartDocker()
    {
        return _dockerRepository.TestRunning() || _dockerRepository.StartDesktop();
    }

    private static List<WslBuildSourceDto> FormatSourceRows(IReadOnlyList<SourceRow> rows)
    {
        List<WslBuildSourceDto> output = [];

        foreach (SourceRow row in rows.OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            output.Add(new WslBuildSourceDto
            {
                Name = row.Name,
                Path = row.Path,
            });
        }

        return output;
    }
}
