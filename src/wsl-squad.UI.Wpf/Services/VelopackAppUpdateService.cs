using System.Diagnostics;
using System.IO;
using System.Net.Http;

using Velopack;
using Velopack.Sources;

using WslSquad.Presentation.Gui.Ports;

namespace WslSquad.UI.Wpf.Services;

public sealed class VelopackAppUpdateService : IAppUpdateService
{
#pragma warning disable S1075 // Official GitHub repository URL used as the default Velopack update feed.
    private const string _defaultRepositoryUrl = "https://github.com/JustVNRR/wsl-squad";
#pragma warning restore S1075

    private readonly UpdateManager _updateManager;
    private UpdateInfo? _pendingUpdate;

    public VelopackAppUpdateService()
        : this(_defaultRepositoryUrl)
    {
    }

    public VelopackAppUpdateService(string repositoryUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryUrl);
        GithubSource source = new(repositoryUrl, accessToken: null, prerelease: false);
        _updateManager = new UpdateManager(source);
    }

    public bool IsInstalled => _updateManager.IsInstalled;

    public string? CurrentVersion => _updateManager.CurrentVersion?.ToString();

    public async Task<string?> CheckAndDownloadUpdateAsync(CancellationToken cancellationToken = default)
    {
        if (!_updateManager.IsInstalled)
        {
            return null;
        }

        try
        {
            UpdateInfo? update = await _updateManager.CheckForUpdatesAsync().ConfigureAwait(false);

            if (update is null)
            {
                return null;
            }

            await _updateManager.DownloadUpdatesAsync(update, cancelToken: cancellationToken).ConfigureAwait(false);
            _pendingUpdate = update;

            return update.TargetFullRelease.Version.ToString();
        }
        catch (Exception ex) when (ex is HttpRequestException
                                       or IOException
                                       or InvalidOperationException
                                       or NotSupportedException
                                       or OperationCanceledException
                                       or TimeoutException)
        {
            Trace.TraceWarning($"[VelopackAppUpdateService] Update check failed: {ex.Message}");

            return null;
        }
    }

    public void ApplyPendingUpdateAndRestart()
    {
        if (!_updateManager.IsInstalled || _pendingUpdate is null)
        {
            return;
        }

        _updateManager.ApplyUpdatesAndRestart(_pendingUpdate);
    }
}
