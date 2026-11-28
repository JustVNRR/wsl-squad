using System.ComponentModel;

using FluentAssertions;

using Moq;

using WslSquad.Core.Dtos;
using WslSquad.Core.Services;
using WslSquad.Presentation.Cli.Adapters;
using WslSquad.Presentation.Cli.Ports;
using WslSquad.Presentation.Workflows;

namespace WslSquad.Presentation.Tests.Workflows;

[Collection("Localizer state")]
public class InstanceWorkflowTests
{
    [Fact]
    public async Task Build_returns_the_service_response()
    {
        BuildDto request = new() { Name = "beta" };
        BuildResponseDto response = new() { InstanceName = "beta" };
        Mock<IInstanceService> service = new();
        service.Setup(s => s.Build(request)).Returns(response);
        service.Setup(s => s.Open("beta")).Returns(new OpenResponseDto { InstanceName = "beta" });
        List<string> messages = [];
        InstanceLifecycleWorkflow workflow = new(service.Object, Mock.Of<IInstanceInteraction>(), messages.Add);

        WorkflowResult<BuildResponseDto> result = await workflow.BuildAsync(request);

        result.Status.Should().Be(WorkflowStatus.Success);
        result.Subject.Should().Be("beta");
        result.Response.Should().BeSameAs(response);
        messages.Should().Contain("Building 'beta'...");
        service.Verify(s => s.Open("beta"), Times.Once);
    }

    [Fact]
    public async Task Build_reports_a_shell_that_does_not_open()
    {
        BuildDto request = new() { Name = "beta" };
        Mock<IInstanceService> service = new();
        service.Setup(s => s.Build(request)).Returns(new BuildResponseDto { InstanceName = "beta" });
        service.Setup(s => s.Open("beta")).Throws(new InvalidOperationException("no terminal"));
        InstanceLifecycleWorkflow workflow = new(service.Object, Mock.Of<IInstanceInteraction>());

        WorkflowResult<BuildResponseDto> result = await workflow.BuildAsync(request);

        result.Status.Should().Be(WorkflowStatus.Success);
        result.Response!.Status.Should().Be(WslRecipeStatus.Warning);
        result.Response.Notices.Should().Contain(notice =>
            notice.Kind == BuildNoticeKind.ShellOpenFailed &&
            notice.TechnicalDetail == "no terminal");
    }

    [Fact]
    public async Task Build_reports_a_service_failure()
    {
        BuildDto request = new() { Name = "beta" };
        Mock<IInstanceService> service = new();
        service.Setup(s => s.Build(request)).Throws(new InvalidOperationException("docker failed"));
        InstanceLifecycleWorkflow workflow = new(service.Object, Mock.Of<IInstanceInteraction>());

        WorkflowResult<BuildResponseDto> result = await workflow.BuildAsync(request);

        result.Status.Should().Be(WorkflowStatus.Failed);
        result.Subject.Should().Be("beta");
        result.Message.Should().Be("docker failed");
    }

    [Fact]
    public async Task Archive_reports_a_missing_instance_as_a_no_target_failure()
    {
        Mock<IInstanceService> service = new();
        service.Setup(s => s.GetAll()).Returns([]);
        Mock<IInstanceView> view = new();
        InstanceStorageWorkflow workflow = new(service.Object, new ViewInstanceInteraction(view.Object));

        WorkflowResult<ArchiveResponseDto> result = await workflow.ArchiveAsync(null);

        result.Status.Should().Be(WorkflowStatus.NoTarget);
        result.Message.Should().Be("No instance is available.");
    }

    [Fact]
    public async Task Restore_reports_a_missing_archive_as_a_no_target_failure()
    {
        Mock<IInstanceService> service = new();
        service.Setup(s => s.GetAll()).Returns([]);
        Mock<IInstanceView> view = new();
        InstanceStorageWorkflow workflow = new(service.Object, new ViewInstanceInteraction(view.Object));

        WorkflowResult<RestoreResponseDto> result = await workflow.RestoreAsync(null);

        result.Status.Should().Be(WorkflowStatus.NoTarget);
        result.Message.Should().Be("No archive is available.");
    }

    [Fact]
    public async Task Open_returns_response_and_captures_win32_failure()
    {
        Mock<IInstanceService> service = new();
        service.Setup(s => s.Open("alpha")).Returns(new OpenResponseDto { InstanceName = "alpha", Profile = true });
        InstanceWorkflow workflow = new(service.Object, Mock.Of<IInstanceInteraction>());

        WorkflowResult<OpenResponseDto> ok = await workflow.OpenAsync("alpha");
        ok.Status.Should().Be(WorkflowStatus.Success);
        ok.Response!.Profile.Should().BeTrue();

        service.Setup(s => s.Open("alpha")).Throws(new Win32Exception("missing wt"));
        WorkflowResult<OpenResponseDto> failed = await workflow.OpenAsync("alpha");
        failed.Status.Should().Be(WorkflowStatus.Failed);
        failed.Message.Should().Contain("missing wt");
    }

    [Fact]
    public async Task Restart_and_manage_packs_and_storage_operations_delegate_to_service()
    {
        Mock<IInstanceService> service = new();
        Mock<IInstanceInteraction> interaction = new();
        service.Setup(s => s.GetAll()).Returns(
        [
            new WslIndexDto { Name = "alpha", Docker = "no" },
            new WslIndexDto { Name = "ALPHA_archive", IsArchive = true },
        ]);
        service.Setup(s => s.Restart("alpha")).Returns(new RestartResponseDto { InstanceName = "alpha" });
        service.Setup(s => s.Compact(It.IsAny<CompactDto>())).Returns(new CompactResponseDto { InstanceName = "alpha" });
        service.Setup(s => s.Duplicate(It.IsAny<DuplicateDto>())).Returns(new DuplicateResponseDto { SourceName = "alpha", CopyName = "beta" });
        service.Setup(s => s.DeleteArchive("ALPHA_archive")).Returns(new DeleteArchiveResponseDto { ArchiveName = "ALPHA_archive" });

        interaction.SetupSequence(i => i.PromptRestart("alpha")).Returns(false).Returns(true);
        interaction.Setup(i => i.PromptCompact("alpha", true)).Returns(new CompactDto { InstanceName = "alpha", ArchiveFirst = true });
        interaction.Setup(i => i.PromptDuplicate("alpha", It.IsAny<IReadOnlyList<string>>()))
            .Returns(new DuplicateDto { SourceName = "alpha", CopyName = "beta" });
        interaction.Setup(i => i.PromptRemove("alpha", true)).Returns(new RemoveDto { InstanceName = "alpha" });
        interaction.Setup(i => i.PromptDeleteArchive("ALPHA_archive")).Returns(true);

        InstanceWorkflow workflow = new(service.Object, interaction.Object);

        (await workflow.RestartAsync("alpha")).Status.Should().Be(WorkflowStatus.Cancelled);
        (await workflow.RestartAsync("alpha")).Status.Should().Be(WorkflowStatus.Success);
        (await workflow.ManagePacksAsync("alpha")).Status.Should().Be(WorkflowStatus.Success);
        (await workflow.CompactAsync("alpha")).Status.Should().Be(WorkflowStatus.Success);
        (await workflow.DuplicateAsync("alpha")).Status.Should().Be(WorkflowStatus.Success);
        (await workflow.RemoveAsync("alpha")).Status.Should().Be(WorkflowStatus.Success);
        (await workflow.DeleteArchiveAsync("ALPHA_archive")).Status.Should().Be(WorkflowStatus.Success);

        service.Verify(s => s.OpenPackManager("alpha"), Times.Once);
        service.Verify(s => s.Remove(It.Is<RemoveDto>(dto => dto.InstanceName == "alpha")), Times.Once);
        interaction.Verify(i => i.PromptRemove("alpha", true), Times.Once);
    }

    [Fact]
    public async Task Appearance_and_docker_workflows_execute_interactions()
    {
        Mock<IInstanceService> service = new();
        Mock<IInstanceInteraction> interaction = new();
        service.Setup(s => s.GetAll()).Returns([new WslIndexDto { Name = "alpha", Docker = "no" }]);
        service.Setup(s => s.GetAppearance("alpha")).Returns(new GetAppearanceResponseDto { Font = "VT323" });
        service.Setup(s => s.GetFonts()).Returns(["VT323"]);
        service.Setup(s => s.GetColorSchemes()).Returns([]);
        service.Setup(s => s.GetIconPairs()).Returns([]);
        service.Setup(s => s.SetAppearance(It.IsAny<SetAppearanceDto>()))
            .Returns(new SetAppearanceResponseDto { InstanceName = "alpha", Changes = [new AppearanceChangeDto(AppearanceChangeKind.Font, "VT323")] });
        service.Setup(s => s.RegisterDocker(It.IsAny<RegisterDockerDto>()))
            .Returns(new RegisterDockerResponseDto { InstanceName = "alpha", Restart = DockerRestartOutcome.Restarted });

        interaction.Setup(i => i.PromptAppearance("alpha", It.IsAny<AppearanceContextDto>()))
            .Returns([new SetAppearanceDto { InstanceName = "alpha", Font = "VT323" }]);
        interaction.Setup(i => i.PromptDocker("alpha", true)).Returns(true);

        InstanceWorkflow workflow = new(service.Object, interaction.Object);

        WorkflowResult<SetAppearanceResponseDto> appearance = await workflow.AppearanceAsync("alpha");
        appearance.Status.Should().Be(WorkflowStatus.Success);
        appearance.Response!.Changes.Should().ContainSingle();

        WorkflowResult<RegisterDockerResponseDto> docker = await workflow.RegisterDockerAsync("alpha");
        docker.Status.Should().Be(WorkflowStatus.Success);
        docker.Response!.Restart.Should().Be(DockerRestartOutcome.Restarted);
    }
}
