using System.Diagnostics;
using System.Globalization;

using WslSquad.Core.Dtos;
using WslSquad.Core.Entities;
using WslSquad.Core.Exceptions;
using WslSquad.Core.Mappers;
using WslSquad.Core.Repositories;

namespace WslSquad.Core.Services;

public sealed partial class InstanceService : IInstanceService
{
    private readonly IInstanceRepository _instanceRepository;
    private readonly IArchiveRepository _archiveRepository;
    private readonly IWslRepository _wslRepository;
    private readonly ITerminalRepository _terminalRepository;
    private readonly IDockerRepository _dockerRepository;
    private readonly IPackCatalogRepository _packCatalogRepository;
    private readonly IConfigRepository _configRepository;
    private readonly IInstanceMapper _instanceMapper;

    public InstanceService(
        IInstanceRepository instanceRepository,
        IArchiveRepository archiveRepository,
        IWslRepository wslRepository,
        ITerminalRepository terminalRepository,
        IDockerRepository dockerRepository,
        IPackCatalogRepository packCatalogRepository,
        IConfigRepository configRepository,
        IInstanceMapper instanceMapper)
    {
        _instanceRepository = instanceRepository;
        _archiveRepository = archiveRepository;
        _wslRepository = wslRepository;
        _terminalRepository = terminalRepository;
        _dockerRepository = dockerRepository;
        _packCatalogRepository = packCatalogRepository;
        _configRepository = configRepository;
        _instanceMapper = instanceMapper;
    }

    public IReadOnlyList<WslIndexDto> GetAll()
    {
        List<WslIndexDto> rows = [];
        IReadOnlyList<string>? dockerNames = _dockerRepository.GetDesktopNames();
        IReadOnlyList<WslPack> packs = _packCatalogRepository.GetAllPacks();

        foreach (WslInstance distro in _wslRepository.GetAllDistros())
        {
            if (!_instanceRepository.HasMarker(distro.Name))
            {
                continue;
            }

            WslInstance? stored = _instanceRepository.GetInstance(distro.Name);
            string family = stored?.Family ?? string.Empty;
            string docker = DockerState(dockerNames, distro.Name);

            distro.Size = _instanceRepository.GetVhdxSize(distro.Name);
            rows.Add(_instanceMapper.ToIndexDto(distro) with
            {
                Family = family,
                Docker = docker,
                Commands = LiveCommands(family, docker, packs),
                Path = _instanceRepository.GetFolder(distro.Name),
            });
        }

        foreach (WslInstance archive in _archiveRepository.GetAllArchives())
        {
            archive.Size = _archiveRepository.GetTarSize(archive.Name);
            rows.Add(_instanceMapper.ToIndexDto(archive) with
            {
                Commands = ArchiveCommands(),
                Path = _archiveRepository.GetFolder(archive.Name),
                Archived = _archiveRepository.GetCreatedAt(archive.Name)
                    .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            });
        }

        return rows;
    }

    public IReadOnlyList<WslOrphanDto> GetOrphans()
    {
        HashSet<string> claimed = new(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        foreach (WslInstance distro in _wslRepository.GetAllDistros())
        {
            string folder = _wslRepository.GetFolder(distro.Name);

            if (folder.Length == 0 || !_instanceRepository.HasMarkerIn(folder))
            {
                continue;
            }

            claimed.Add(folder.TrimEnd('\\'));
        }

        List<WslOrphanDto> rows = [];

        foreach (string name in _instanceRepository.GetMarkedFolders())
        {
            string folder = _instanceRepository.GetFolder(name);

            if (claimed.Contains(folder.TrimEnd('\\')))
            {
                continue;
            }

            rows.Add(new WslOrphanDto
            {
                Name = name,
                Path = folder,
                Size = _instanceRepository.GetVhdxSize(name),
            });
        }

        return rows;
    }

    public IReadOnlyList<string> GetRunningNames()
    {
        return _wslRepository.GetRunningNames();
    }

    public OpenResponseDto Open(string instanceName)
    {
        bool onboardingPending =
            _wslRepository.RunInInstance(
                instanceName,
                "root",
                ["test", "-x", "/root/onboarding.sh"],
                string.Empty) == 0;
        bool hasProfile = _terminalRepository.HasWslProfile(instanceName);

        if (onboardingPending && !hasProfile)
        {
            _wslRepository.OpenBareShellAsRoot(instanceName);

            return new OpenResponseDto { InstanceName = instanceName, Profile = false };
        }

        if (hasProfile)
        {
            _terminalRepository.TouchSettings();
            _wslRepository.OpenProfile(instanceName);

            return new OpenResponseDto { InstanceName = instanceName, Profile = true };
        }

        _wslRepository.OpenBareShell(instanceName);

        return new OpenResponseDto { InstanceName = instanceName, Profile = false };
    }

    public void OpenPackManager(string instanceName)
    {
        WslInstance? stored = _instanceRepository.GetInstance(instanceName);
        string family = stored?.Family ?? string.Empty;

        if (!CanManagePacks(family, _packCatalogRepository.GetAllPacks()))
        {
            throw new WslSquadException(WslSquadErrorCode.PackManagerUnavailable, instanceName);
        }

        string script = CatalogBootstrap.ReadText("ingredients/manage-packs.sh");
        string cleanup = CatalogBootstrap.ReadText("packs/cleanup_orphans.sh");
        string bootstrap = CatalogBootstrap.ReadText("ingredients/manage-packs-bootstrap.sh");
        bool hasProfile = _terminalRepository.HasWslProfile(instanceName);

        _wslRepository.SavePackManager(
            instanceName,
            script,
            cleanup,
            bootstrap,
            _packCatalogRepository.GetRoot());

        if (hasProfile)
        {
            _terminalRepository.TouchSettings();
        }

        _wslRepository.OpenPackManager(instanceName, hasProfile);
    }

    private static ArchiveDto ArchiveDtoFor(string name)
    {
        return new ArchiveDto
        {
            InstanceName = name,
            Format = "tar.gz",
            Permit = true,
        };
    }

    private static IReadOnlyList<WslCommandDto> LiveCommands(
        string family,
        string docker,
        IReadOnlyList<WslPack> packs)
    {
        List<WslCommandKind> kinds = [WslCommandKind.Shell, WslCommandKind.Restart];

        if (CanManagePacks(family, packs))
        {
            kinds.Add(WslCommandKind.ManagePacks);
        }

        kinds.Add(WslCommandKind.Appearance);
        kinds.Add(WslCommandKind.Duplicate);
        kinds.Add(WslCommandKind.Archive);
        kinds.Add(WslCommandKind.Compact);

        if (docker == "yes")
        {
            kinds.Add(WslCommandKind.UnregisterDocker);
        }
        else if (docker == "no")
        {
            kinds.Add(WslCommandKind.RegisterDocker);
        }

        kinds.Add(WslCommandKind.Remove);

        return [.. kinds.Select(kind => new WslCommandDto { Kind = kind })];
    }

    private static IReadOnlyList<WslCommandDto> ArchiveCommands()
    {
        return
        [
            new WslCommandDto { Kind = WslCommandKind.Restore },
            new WslCommandDto { Kind = WslCommandKind.DeleteArchive },
        ];
    }

    private static bool CanManagePacks(string family, IReadOnlyList<WslPack> packs)
    {
        return !string.IsNullOrEmpty(family) &&
               packs.Any(pack =>
                   pack.Offered &&
                   string.Equals(pack.Family, family, StringComparison.OrdinalIgnoreCase));
    }

    private static string DockerState(IReadOnlyList<string>? dockerNames, string name)
    {
        if (dockerNames is null)
        {
            return "unknown";
        }

        return dockerNames.Contains(name) ? "yes" : "no";
    }

    private void RestartAfterWork(string instanceName, bool faulted)
    {
        if (!faulted)
        {
            _wslRepository.Start(instanceName);

            return;
        }

        try
        {
            _wslRepository.Start(instanceName);
        }
        catch (InvalidOperationException ex)
        {
            Trace.TraceWarning($"[InstanceService] Could not restart '{instanceName}' after failure: {ex.Message}");
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[InstanceService] Could not delete '{path}': {ex.Message}");
        }
    }
}
