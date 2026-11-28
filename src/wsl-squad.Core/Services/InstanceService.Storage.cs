using WslSquad.Core.Dtos;
using WslSquad.Core.Entities;
using WslSquad.Core.Exceptions;
using WslSquad.Core.Formatting;

namespace WslSquad.Core.Services;

public sealed partial class InstanceService
{
    public ArchiveResponseDto Archive(ArchiveDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string name = dto.InstanceName ?? string.Empty;
        string format = string.IsNullOrEmpty(dto.Format) ? "tar.gz" : dto.Format;
        string archiveName = $"{name}_archive";
        string archiveDir = _archiveRepository.GetFolder(archiveName);
        string archiveTar = Path.Combine(archiveDir, $"{archiveName}.{format}");

        long diskBytes = _instanceRepository.GetVhdxSize(name);
        long freeBytes = _instanceRepository.GetFreeSpace(archiveDir);

        if (freeBytes < diskBytes)
        {
            string drive = (Path.GetPathRoot(Path.GetFullPath(archiveDir)) ?? string.Empty).TrimEnd('\\');

            throw new WslSquadException(
                WslSquadErrorCode.InsufficientDiskSpace,
                drive,
                $"needed {SizeFormatter.Format(diskBytes)}, free {SizeFormatter.Format(freeBytes)}");
        }

        bool stopped = false;

        if (_wslRepository.GetRunningNames().Contains(name))
        {
            if (!dto.Permit)
            {
                throw new WslSquadException(WslSquadErrorCode.InstanceRunning, name);
            }

            _wslRepository.Terminate(name);
            stopped = true;
        }

        WslInstance stored = _instanceRepository.GetInstance(name);
        WslTheme theme = stored.Theme ?? WslTheme.Default();
        string parentDir = Path.GetDirectoryName(archiveDir) ?? string.Empty;
        string stagingTar = Path.Combine(parentDir, $"{archiveName}.{Guid.NewGuid():N}.{format}.tmp");
        bool faulted = false;

        try
        {
            if (parentDir.Length > 0)
            {
                Directory.CreateDirectory(parentDir);
            }

            _wslRepository.Export(name, stagingTar, format);

            if (_archiveRepository.HasArchive(archiveName))
            {
                _archiveRepository.DeleteArchive(archiveName);
            }

            _archiveRepository.EnsureFolder(archiveName);
            Directory.CreateDirectory(archiveDir);
            File.Move(stagingTar, archiveTar, overwrite: true);

            if (_instanceRepository.HasIcon(name))
            {
                _archiveRepository.SaveIcon(archiveName, _instanceRepository.GetIconPath(name));
                theme.IconPath = _archiveRepository.GetIconPath(archiveName);
            }

            WslInstance archive = new()
            {
                Name = archiveName,
                IsArchive = true,
                Family = stored.Family,
                Theme = theme,
            };

            _archiveRepository.SaveInstance(archive, _dockerRepository.GetDesktopState(name));
        }
        catch
        {
            faulted = true;
            TryDeleteFile(stagingTar);
            throw;
        }
        finally
        {
            if (stopped)
            {
                RestartAfterWork(name, faulted);
            }
        }

        return new ArchiveResponseDto
        {
            InstanceName = name,
            ArchiveDir = archiveDir,
            Tar = archiveTar,
            LookFont = theme.FontName,
            LookColourScheme = theme.ColorScheme,
            Docker = _dockerRepository.GetDesktopState(name),
            Stopped = stopped,
        };
    }

    public RestoreResponseDto Restore(RestoreDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string archiveName = dto.ArchiveName ?? string.Empty;
        string name = dto.InstanceName ?? string.Empty;

        foreach (WslInstance distro in _wslRepository.GetAllDistros())
        {
            if (string.Equals(distro.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                string registered = _wslRepository.GetFolder(name);

                throw new WslSquadException(
                    WslSquadErrorCode.InstanceAlreadyExists,
                    name,
                    $"registered at '{registered}'");
            }
        }

        string installPath = _instanceRepository.GetFolder(name);

        if (Directory.Exists(installPath))
        {
            throw new WslSquadException(WslSquadErrorCode.TargetFolderExists, installPath);
        }

        string tar = _archiveRepository.GetTar(archiveName);

        if (tar.Length == 0)
        {
            throw new WslSquadException(
                WslSquadErrorCode.ArchiveTarMissing,
                _archiveRepository.GetFolder(archiveName));
        }

        _wslRepository.Import(name, installPath, tar);
        _instanceRepository.WriteMarker(name, "restore");

        WslInstance stored = _archiveRepository.GetInstance(archiveName);
        WslTheme theme = stored.Theme ?? WslTheme.Default();

        if (_archiveRepository.HasIcon(archiveName))
        {
            _instanceRepository.SaveIcon(name, _archiveRepository.GetIconPath(archiveName));
            theme.IconPath = _instanceRepository.GetIconPath(name);
        }

        string profileGuid = _terminalRepository.GetProfileGuid(name);

        if (profileGuid.Length > 0)
        {
            _terminalRepository.SaveFragment(name, profileGuid, theme);
        }

        WslInstance instance = new()
        {
            Name = name,
            Family = stored.Family,
            Theme = theme,
        };

        _instanceRepository.SaveInstance(instance, string.Empty);
        _terminalRepository.TouchSettings();

        string carried = _archiveRepository.GetDocker(archiveName);

        if (carried == "yes" && _dockerRepository.GetDesktopState(name) == "no")
        {
            _dockerRepository.SetDesktopState(name);
            _dockerRepository.RestartDesktop();
        }

        return new RestoreResponseDto { ArchiveName = archiveName, InstanceName = name };
    }

    public DeleteArchiveResponseDto DeleteArchive(string archive)
    {
        _archiveRepository.DeleteArchive(archive);

        return new DeleteArchiveResponseDto { ArchiveName = archive };
    }

    public DuplicateResponseDto Duplicate(DuplicateDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string source = dto.SourceName ?? string.Empty;
        string copy = dto.CopyName ?? string.Empty;

        foreach (WslInstance distro in _wslRepository.GetAllDistros())
        {
            if (string.Equals(distro.Name, copy, StringComparison.OrdinalIgnoreCase))
            {
                throw new WslSquadException(WslSquadErrorCode.InstanceAlreadyExists, copy);
            }
        }

        foreach (WslInstance archive in _archiveRepository.GetAllArchives())
        {
            if (string.Equals(archive.Name, copy, StringComparison.OrdinalIgnoreCase))
            {
                throw new WslSquadException(WslSquadErrorCode.InstanceAlreadyExists, copy);
            }
        }

        string destination = _instanceRepository.GetFolder(copy);
        long diskBytes = _instanceRepository.GetVhdxSize(source);
        long needed = 2 * diskBytes;
        long freeBytes = _instanceRepository.GetFreeSpace(destination);

        if (freeBytes < needed)
        {
            string drive = (Path.GetPathRoot(Path.GetFullPath(destination)) ?? string.Empty).TrimEnd('\\');

            throw new WslSquadException(
                WslSquadErrorCode.InsufficientDiskSpace,
                drive,
                $"needed {SizeFormatter.Format(needed)}, free {SizeFormatter.Format(freeBytes)}");
        }

        WslInstance stored = _instanceRepository.GetInstance(source);
        WslTheme theme = _terminalRepository.GetAppearance(source);
        WslTheme? storedTheme = stored.Theme;

        if (storedTheme?.Icon is { Text.Length: > 0 } storedIcon)
        {
            theme.SetIcon(storedIcon);
        }

        string dockerCarried = _dockerRepository.GetDesktopState(source);
        bool stopped = false;

        if (_wslRepository.GetRunningNames().Contains(source))
        {
            _wslRepository.Terminate(source);
            stopped = true;
        }

        string tempTar = Path.Combine(Path.GetDirectoryName(destination) ?? string.Empty, $"{copy}-export.tar.gz");
        bool faulted = false;

        try
        {
            _wslRepository.Export(source, tempTar, "tar.gz");
            _wslRepository.Import(copy, destination, tempTar);
            _instanceRepository.WriteMarker(copy, "duplicate");

            if (_instanceRepository.HasIcon(source))
            {
                _instanceRepository.SaveIcon(copy, _instanceRepository.GetIconPath(source));
                theme.IconPath = _instanceRepository.GetIconPath(copy);
            }

            string profileGuid = _terminalRepository.GetProfileGuid(copy);

            if (profileGuid.Length > 0)
            {
                _terminalRepository.SaveFragment(copy, profileGuid, theme);
            }

            WslInstance instance = new()
            {
                Name = copy,
                Family = stored.Family,
                Theme = theme,
            };

            _instanceRepository.SaveInstance(instance, string.Empty);
            _terminalRepository.TouchSettings();

            if (dockerCarried == "yes" && _dockerRepository.GetDesktopState(copy) == "no")
            {
                _dockerRepository.SetDesktopState(copy);
                _dockerRepository.RestartDesktop();
            }
        }
        catch
        {
            faulted = true;
            throw;
        }
        finally
        {
            TryDeleteFile(tempTar);

            if (stopped)
            {
                RestartAfterWork(source, faulted);
            }
        }

        return new DuplicateResponseDto { SourceName = source, CopyName = copy };
    }
}
