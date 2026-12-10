using System.ComponentModel;

using FluentAssertions;

using Moq;

using WslSquad.Core.Dtos;
using WslSquad.Core.Services;
using WslSquad.Presentation.Gui.Ports;
using WslSquad.Presentation.Localization;
using WslSquad.Presentation.Tests.Support;
using WslSquad.Presentation.Gui.ViewModels;

namespace WslSquad.Presentation.Tests.ViewModels;

[Collection("Localizer state")]
public sealed class MainWindowViewModelTests : IDisposable
{
    private readonly Mock<IInstanceService> _instance = new();
    private readonly Mock<IFleetService> _fleet = new();
    private readonly Mock<IPackCatalogService> _catalogue = new();
    private readonly TestThemeService _ui = new();
    private readonly TestLanguageService _languages = new();
    private readonly TestDialogService _dialogs = new();
    private readonly RecordingLogger _logger = new();
    private readonly MainWindowViewModel _viewModel;

    public MainWindowViewModelTests()
    {
        _fleet.Setup(fleet => fleet.GetRoot()).Returns("/fleet");
        _instance.Setup(service => service.GetAll()).Returns(
        [
            new WslIndexDto { Name = "alpha", Size = 2048, Docker = "no" },
        ]);
        _instance.Setup(service => service.GetRecipes()).Returns([]);
        _catalogue.Setup(catalogue => catalogue.GetAllPacks()).Returns([]);
        _ui.Theme = new UiThemeSettings
        {
            FontFamily = "VT323",
            FontSize = 15,
            ColourSet = "amber",
            ColourVariant = "Dark",
        };

        _viewModel = new MainWindowViewModel(
            _instance.Object,
            _fleet.Object,
            _ui,
            _languages,
            _catalogue.Object,
            _dialogs,
            _logger);
    }

    [Fact]
    public async Task Refresh_loads_the_root_and_the_rows()
    {
        await _viewModel.RefreshCommand.ExecuteAsync(null);

        _viewModel.Root.Should().Be("/fleet");
        _viewModel.Rows.Should().ContainSingle();
        _viewModel.Rows[0].Name.Should().Be("alpha");
        _viewModel.Rows[0].Size.Should().Be("2 KB");
        _logger.Entries.Should().Contain(entry => entry.Message == "1 row(s) loaded.");
    }

    [Fact]
    public async Task Refresh_reports_an_empty_fleet()
    {
        _instance.Setup(service => service.GetAll()).Returns([]);

        await _viewModel.RefreshCommand.ExecuteAsync(null);

        _viewModel.Rows.Should().BeEmpty();
        _logger.Entries.Should().Contain(entry => entry.Message == "No WSL SQUAD instances found.");
    }

    [Fact]
    public async Task Refresh_reports_a_read_error()
    {
        _fleet.Setup(fleet => fleet.GetRoot()).Throws(new InvalidOperationException("gone"));

        await _viewModel.RefreshCommand.ExecuteAsync(null);

        _logger.Entries.Should().Contain(entry => entry.Level == "ERROR");
        _dialogs.Errors.Should().ContainSingle();
    }

    [Fact]
    public void Theme_toggles_and_persists_the_variant()
    {
        _viewModel.ThemeCommand.Execute(null);

        _viewModel.Variant.Should().Be("Light");
        _ui.Theme.ColourVariant.Should().Be("Light");
    }

    [Fact]
    public async Task A_busy_window_ignores_row_actions()
    {
        _viewModel.Busy = true;

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.Shell));

        _viewModel.Free.Should().BeFalse();
        _instance.Verify(service => service.Open(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task A_row_action_blocks_another_while_the_rows_load()
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _instance.Setup(service => service.GetAll()).Returns(() =>
        {
            started.TrySetResult();
            release.Task.GetAwaiter().GetResult();

            return [new WslIndexDto { Name = "alpha", Size = 2048, Docker = "no" }];
        });

        Task first = _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.Archive));

        await started.Task;

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.Shell));

        release.SetResult();
        await first;

        _instance.Verify(service => service.Open(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task A_busy_window_ignores_add()
    {
        _viewModel.Busy = true;
        _dialogs.BuildAnswer = BuildDto.FromRecipe("beta", "default", "/x");

        await _viewModel.AddCommand.ExecuteAsync(null);

        _instance.Verify(service => service.Build(It.IsAny<BuildDto>()), Times.Never);
    }

    [Fact]
    public async Task Open_calls_the_instance_service()
    {
        _instance.Setup(service => service.Open("alpha")).Returns(new OpenResponseDto { InstanceName = "alpha" });

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.Shell));

        _instance.Verify(service => service.Open("alpha"), Times.Once);
    }

    [Fact]
    public async Task Archive_uses_the_dialogue_request()
    {
        ArchiveDto request = new() { InstanceName = "alpha", Format = "tar.gz", Permit = true };
        _dialogs.ArchiveAnswer = request;

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.Archive));

        _instance.Verify(service => service.Archive(request), Times.Once);
    }

    [Fact]
    public async Task Add_runs_the_build_through_the_workflow()
    {
        BuildDto request = BuildDto.FromRecipe("beta", "default", "/x");
        _dialogs.BuildAnswer = request;
        _instance.Setup(service => service.Build(request))
            .Returns(new BuildResponseDto { InstanceName = "beta" });

        await _viewModel.AddCommand.ExecuteAsync(null);

        _instance.Verify(service => service.Build(request), Times.Once);
    }

    [Fact]
    public async Task Add_surfaces_the_build_notices()
    {
        BuildDto request = BuildDto.FromRecipe("beta", "default", "/x");
        _dialogs.BuildAnswer = request;
        _instance.Setup(service => service.Build(request)).Returns(new BuildResponseDto
        {
            InstanceName = "beta",
            Status = WslRecipeStatus.Warning,
            Notices = [new BuildNoticeDto(BuildNoticeKind.ImageSaveFailed, "/x/beta.tar")],
        });

        await _viewModel.AddCommand.ExecuteAsync(null);

        _logger.Entries.Should().Contain(entry =>
            entry.Message != null &&
            entry.Message.Contains("could not be saved", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Docker_registers_when_the_row_is_not_registered()
    {
        await _viewModel.RefreshCommand.ExecuteAsync(null);
        _dialogs.DockerRegisterAnswer = true;

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.RegisterDocker));

        _instance.Verify(service => service.RegisterDocker(It.Is<RegisterDockerDto>(dto =>
            dto.InstanceName == "alpha" && dto.Restart)), Times.Once);
    }

    [Fact]
    public async Task Docker_registration_reloads_the_row_actions()
    {
        bool registered = false;
        _instance.Setup(service => service.GetAll()).Returns(() =>
        [
            new WslIndexDto
            {
                Name = "alpha",
                Docker = registered ? "yes" : "no",
                Commands =
                [
                    new WslCommandDto
                    {
                        Kind = registered ? WslCommandKind.UnregisterDocker : WslCommandKind.RegisterDocker,
                    },
                ],
            },
        ]);
        _instance.Setup(service => service.RegisterDocker(It.IsAny<RegisterDockerDto>()))
            .Returns(() =>
            {
                registered = true;

                return new RegisterDockerResponseDto
                {
                    InstanceName = "alpha",
                    Restart = DockerRestartOutcome.NotRequested,
                };
            });
        _dialogs.DockerRegisterAnswer = true;
        await _viewModel.RefreshCommand.ExecuteAsync(null);

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.RegisterDocker));

        _viewModel.Rows[0].Commands.Select(item => item.Kind).Should()
            .Contain(WslCommandKind.UnregisterDocker)
            .And.NotContain(WslCommandKind.RegisterDocker);
    }

    [Fact]
    public async Task Docker_unregistration_reloads_the_row_actions()
    {
        bool registered = true;
        _instance.Setup(service => service.GetAll()).Returns(() =>
        [
            new WslIndexDto
            {
                Name = "alpha",
                Docker = registered ? "yes" : "no",
                Commands =
                [
                    new WslCommandDto
                    {
                        Kind = registered ? WslCommandKind.UnregisterDocker : WslCommandKind.RegisterDocker,
                    },
                ],
            },
        ]);
        _instance.Setup(service => service.UnregisterDocker(It.IsAny<UnregisterDockerDto>()))
            .Returns(() =>
            {
                registered = false;

                return new UnregisterDockerResponseDto
                {
                    InstanceName = "alpha",
                    Restart = DockerRestartOutcome.NotRequested,
                };
            });
        _dialogs.DockerRegisterAnswer = true;
        await _viewModel.RefreshCommand.ExecuteAsync(null);

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.UnregisterDocker));

        _viewModel.Rows[0].Commands.Select(item => item.Kind).Should()
            .Contain(WslCommandKind.RegisterDocker)
            .And.NotContain(WslCommandKind.UnregisterDocker);
    }

    [Fact]
    public async Task Editing_packs_opens_the_distro_manager()
    {
        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.ManagePacks));

        _instance.Verify(service => service.OpenPackManager("alpha"), Times.Once);
    }

    [Fact]
    public async Task Editing_packs_reports_a_manager_failure()
    {
        _instance.Setup(service => service.OpenPackManager("alpha"))
            .Throws(new InvalidOperationException("no terminal"));

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.ManagePacks));

        _dialogs.Errors.Should().ContainSingle(entry =>
            (entry.Message ?? string.Empty).Contains("no terminal", StringComparison.Ordinal));
    }

    [Fact]
    public void Theme_toggles_and_reapplies_the_look()
    {
        _viewModel.ThemeCommand.Execute(null);

        _ui.Theme.ColourVariant.Should().Be("Light");
        _viewModel.Variant.Should().Be("Light");
        _ui.Previewed.Should().Contain(("VT323", 15, "amber", "Light"));
    }

    [Fact]
    public async Task Settings_applies_the_outcome()
    {
        _dialogs.SettingsAnswer = new SettingsDto(
            new SettingsAppearanceDto
            {
                Font = "Cascadia",
                FontSize = 13,
                ColourScheme = "amber",
                Variant = "Dark",
            },
            null);

        await _viewModel.SettingsCommand.ExecuteAsync(null);

        _ui.Theme.FontFamily.Should().Be("Cascadia");
        _ui.Theme.FontSize.Should().Be(13);
        _viewModel.ColourSet.Should().Be("amber");
    }

    [Fact]
    public async Task Settings_moves_the_fleet_when_a_new_root_is_given()
    {
        _dialogs.SettingsAnswer = new SettingsDto(
            new SettingsAppearanceDto
            {
                Font = "Cascadia",
                FontSize = 13,
                ColourScheme = "amber",
                Variant = "Dark",
            },
            "/new");
        _fleet.Setup(fleet => fleet.Migrate("/new")).Returns(new MigrateResponseDto { Target = "/new" });

        await _viewModel.SettingsCommand.ExecuteAsync(null);

        _fleet.Verify(fleet => fleet.Migrate("/new"), Times.Once);
        _logger.Entries.Should().Contain(entry => entry.Message == "Migrate : /new");
    }

    [Fact]
    public async Task Remove_uses_the_dialogue_request()
    {
        RemoveDto request = new() { InstanceName = "alpha", ArchiveFirst = true };
        _dialogs.RemoveAnswer = request;

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.Remove));

        _instance.Verify(service => service.Remove(request), Times.Once);
    }

    [Fact]
    public async Task Load_and_workflow_handle_win32_and_io_exceptions()
    {
        _fleet.Setup(fleet => fleet.GetRoot()).Throws(new Win32Exception("missing"));

        await _viewModel.RefreshCommand.ExecuteAsync(null);

        _dialogs.Errors.Should().ContainSingle();

        _instance.Setup(service => service.Open("alpha")).Throws(new IOException("pipe broken"));

        await _viewModel.RunRowCommand.ExecuteAsync(
            new InstanceCommandParameter("alpha", WslCommandKind.Shell));

        _dialogs.Errors.Should().HaveCount(2);
    }

    [Fact]
    public void Theme_uses_localized_variant_name_in_french()
    {
        Localizer.Instance.SetLanguage("fr");

        try
        {
            _viewModel.ThemeCommand.Execute(null);

            _logger.Entries.Should().Contain(entry =>
                entry.Message != null &&
                entry.Message.Contains("clair", StringComparison.Ordinal));
        }
        finally
        {
            Localizer.Instance.SetLanguage(Localizer.English);
        }
    }

    [Fact]
    public void Dispose_detaches_localizer_subscription()
    {
        _viewModel.Dispose();
        _instance.Invocations.Clear();

        Localizer.Instance.SetLanguage("fr");

        try
        {
            _instance.Verify(service => service.GetAll(), Times.Never);
        }
        finally
        {
            Localizer.Instance.SetLanguage(Localizer.English);
        }
    }

    [Fact]
    public void Version_properties_use_the_update_service_when_present_and_fall_back_otherwise()
    {
        _viewModel.AppVersion.Should().NotBeNullOrWhiteSpace();
        _viewModel.AppVersionTag.Should().Be($"v{_viewModel.AppVersion}");
        _viewModel.WindowTitle.Should().Be($"WSL SQUAD v{_viewModel.AppVersion}");

        Mock<IAppUpdateService> updates = new();
        updates.SetupGet(service => service.CurrentVersion).Returns("v2.3.4");

        using MainWindowViewModel withUpdates = new(
            _instance.Object,
            _fleet.Object,
            _ui,
            _languages,
            _catalogue.Object,
            _dialogs,
            _logger,
            updates.Object);

        withUpdates.AppVersion.Should().Be("2.3.4");
        withUpdates.AppVersionTag.Should().Be("v2.3.4");
        withUpdates.WindowTitle.Should().Be("WSL SQUAD v2.3.4");
    }

    [Fact]
    public async Task Background_update_check_exposes_pending_version_only_when_installed_and_available()
    {
        Mock<IAppUpdateService> notInstalled = new();
        notInstalled.SetupGet(service => service.IsInstalled).Returns(false);

        using MainWindowViewModel portable = new(
            _instance.Object,
            _fleet.Object,
            _ui,
            _languages,
            _catalogue.Object,
            _dialogs,
            _logger,
            notInstalled.Object);

        await portable.CheckForUpdatesInBackgroundAsync();

        portable.HasPendingUpdate.Should().BeFalse();
        notInstalled.Verify(
            service => service.CheckAndDownloadUpdateAsync(It.IsAny<CancellationToken>()),
            Times.Never);

        Mock<IAppUpdateService> installed = new();
        installed.SetupGet(service => service.IsInstalled).Returns(true);
        installed.SetupGet(service => service.CurrentVersion).Returns("1.0.0");
        installed
            .Setup(service => service.CheckAndDownloadUpdateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("1.2.0");

        using MainWindowViewModel updatable = new(
            _instance.Object,
            _fleet.Object,
            _ui,
            _languages,
            _catalogue.Object,
            _dialogs,
            _logger,
            installed.Object);

        await updatable.CheckForUpdatesInBackgroundAsync();

        updatable.HasPendingUpdate.Should().BeTrue();
        updatable.PendingUpdateVersion.Should().Be("1.2.0");
        updatable.PendingUpdateLabel.Should().Be("Update v1.2.0");
    }

    [Fact]
    public async Task Apply_pending_update_restarts_only_when_idle()
    {
        Mock<IAppUpdateService> installed = new();
        installed.SetupGet(service => service.IsInstalled).Returns(true);
        installed
            .Setup(service => service.CheckAndDownloadUpdateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("1.2.0");

        using MainWindowViewModel vm = new(
            _instance.Object,
            _fleet.Object,
            _ui,
            _languages,
            _catalogue.Object,
            _dialogs,
            _logger,
            installed.Object);

        await vm.CheckForUpdatesInBackgroundAsync();

        vm.Busy = true;
        vm.ApplyPendingUpdateCommand.Execute(null);
        installed.Verify(service => service.ApplyPendingUpdateAndRestart(), Times.Never);

        vm.Busy = false;
        vm.ApplyPendingUpdateCommand.Execute(null);
        installed.Verify(service => service.ApplyPendingUpdateAndRestart(), Times.Once);
    }

    public void Dispose()
    {
        _viewModel.Dispose();
    }
}
