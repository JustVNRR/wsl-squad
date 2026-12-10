namespace WslSquad.Presentation.Gui.Ports;

public interface IAppUpdateService
{
    bool IsInstalled { get; }

    string? CurrentVersion { get; }

    Task<string?> CheckAndDownloadUpdateAsync(CancellationToken cancellationToken = default);

    void ApplyPendingUpdateAndRestart();
}
