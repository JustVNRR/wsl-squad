using System.Diagnostics;
using System.Text.Json;

using WslSquad.Core.Dtos;
using WslSquad.Core.Exceptions;
using WslSquad.Core.Repositories;

namespace WslSquad.Core.Services;

public sealed partial class InstanceService
{
    public RegisterDockerResponseDto RegisterDocker(RegisterDockerDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string name = dto.InstanceName ?? string.Empty;
        DockerRestartOutcome restart = DockerRestartOutcome.NotRequested;

        try
        {
            _dockerRepository.SetDesktopState(name);
        }
        catch (Exception exception) when (
            exception is not WslSquadException and (IOException or InvalidOperationException or JsonException))
        {
            throw new WslSquadException(
                WslSquadErrorCode.DockerSettingsWriteFailed,
                name,
                exception.Message,
                exception);
        }

        if (dto.Restart)
        {
            restart = DockerRestartOutcome.Pending;

            if (_dockerRepository.TestRunning())
            {
                if (_dockerRepository.RestartDesktop())
                {
                    restart = DockerRestartOutcome.Restarted;
                }
            }
            else if (_dockerRepository.StartDesktop())
            {
                restart = DockerRestartOutcome.Started;
            }
        }

        return new RegisterDockerResponseDto { InstanceName = name, Restart = restart };
    }

    public UnregisterDockerResponseDto UnregisterDocker(UnregisterDockerDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string name = dto.InstanceName ?? string.Empty;
        DockerRestartOutcome restart = DockerRestartOutcome.NotRequested;

        try
        {
            _dockerRepository.RemoveDesktopState(name);
        }
        catch (Exception exception) when (
            exception is not WslSquadException and (IOException or InvalidOperationException or JsonException))
        {
            throw new WslSquadException(
                WslSquadErrorCode.DockerSettingsWriteFailed,
                name,
                exception.Message,
                exception);
        }

        if (dto.Restart && _dockerRepository.TestRunning())
        {
            restart = _dockerRepository.RestartDesktop()
                ? DockerRestartOutcome.Restarted
                : DockerRestartOutcome.Pending;
        }

        return new UnregisterDockerResponseDto { InstanceName = name, Restart = restart };
    }

    public RestartResponseDto Restart(string instanceName)
    {
        try
        {
            _wslRepository.Terminate(instanceName);
        }
        catch (WslSquadException exception)
        {
            throw new WslSquadException(
                WslSquadErrorCode.RestartStopFailed,
                instanceName,
                exception.TechnicalDetail ?? exception.Code.ToString(),
                exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new WslSquadException(
                WslSquadErrorCode.RestartStopFailed,
                instanceName,
                exception.Message,
                exception);
        }

        try
        {
            _wslRepository.Start(instanceName);
        }
        catch (WslSquadException exception)
        {
            throw new WslSquadException(
                WslSquadErrorCode.RestartStartFailed,
                instanceName,
                exception.TechnicalDetail ?? exception.Code.ToString(),
                exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new WslSquadException(
                WslSquadErrorCode.RestartStartFailed,
                instanceName,
                exception.Message,
                exception);
        }

        return new RestartResponseDto { InstanceName = instanceName };
    }

    public void Remove(RemoveDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string name = dto.InstanceName ?? string.Empty;

        if (dto.ArchiveFirst)
        {
            try
            {
                Archive(ArchiveDtoFor(name));
            }
            catch (WslSquadException exception) when (exception.Code == WslSquadErrorCode.InsufficientDiskSpace)
            {
                throw;
            }
            catch (WslSquadException exception)
            {
                throw new WslSquadException(
                    WslSquadErrorCode.ArchiveFailed,
                    null,
                    exception.TechnicalDetail ?? exception.Code.ToString(),
                    exception);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                throw new WslSquadException(
                    WslSquadErrorCode.ArchiveFailed,
                    null,
                    exception.Message,
                    exception);
            }
        }

        _wslRepository.TerminateQuietly(name);
        _wslRepository.Unregister(name);
        _instanceRepository.RemoveFolder(name);

        WslGuids fragments = _terminalRepository.GetWslGuids(name);
        _terminalRepository.PruneGhostEntries(name, fragments.Guids);
        _terminalRepository.DeleteFragment(name);
        _terminalRepository.RemoveStaleFragments(fragments.Guids);

        try
        {
            _dockerRepository.RemoveDesktopState(name);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Trace.TraceWarning($"[InstanceService] Could not remove Docker Desktop state for '{name}': {ex.Message}");
        }
    }

    public CompactResponseDto Compact(CompactDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        string name = dto.InstanceName ?? string.Empty;
        bool archived = false;

        if (dto.ArchiveFirst)
        {
            try
            {
                Archive(ArchiveDtoFor(name));
            }
            catch (WslSquadException exception) when (exception.Code == WslSquadErrorCode.InsufficientDiskSpace)
            {
                throw;
            }
            catch (WslSquadException exception)
            {
                throw new WslSquadException(
                    WslSquadErrorCode.CompactFailed,
                    null,
                    exception.TechnicalDetail ?? exception.Code.ToString(),
                    exception);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                throw new WslSquadException(
                    WslSquadErrorCode.CompactFailed,
                    null,
                    exception.Message,
                    exception);
            }

            archived = true;
        }

        bool wasRunning = _wslRepository.GetRunningNames().Contains(name);
        long sizeBefore = _instanceRepository.GetVhdxSize(name);
        _wslRepository.Compact(name);
        long sizeAfter = _instanceRepository.GetVhdxSize(name);
        bool restarted = false;

        if (wasRunning)
        {
            try
            {
                _wslRepository.Start(name);
                restarted = true;
            }
            catch (InvalidOperationException ex)
            {
                Trace.TraceWarning($"[InstanceService] Failed to restart '{name}' after compact: {ex.Message}");
            }
        }

        return new CompactResponseDto
        {
            InstanceName = name,
            Archived = archived,
            Restarted = restarted,
            SizeBefore = sizeBefore,
            SizeAfter = sizeAfter,
            Gained = sizeBefore - sizeAfter,
        };
    }
}
