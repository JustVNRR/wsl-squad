using WslSquad.Core.Dtos;
using WslSquad.Core.Services;
using WslSquad.Core.Validation;
using WslSquad.Presentation.Localization;

namespace WslSquad.Presentation.Workflows;

public sealed class InstanceIntegrationWorkflow : WorkflowBase
{
    private readonly IInstanceInteraction _interaction;

    public InstanceIntegrationWorkflow(
        IInstanceService service,
        IInstanceInteraction interaction,
        Action<string>? executionStarted = null)
        : base(service, executionStarted)
    {
        _interaction = interaction;
    }

    public Task<WorkflowResult<RegisterDockerResponseDto>> RegisterDockerAsync(string? target)
    {
        return RunDockerAsync(
            target,
            register: true,
            name => Localizer.Instance.Format("ProgressRegisteringDocker", name),
            (name, restart) => Service.RegisterDocker(new RegisterDockerDto
            {
                InstanceName = name,
                Restart = restart,
            }));
    }

    public Task<WorkflowResult<UnregisterDockerResponseDto>> UnregisterDockerAsync(string? target)
    {
        return RunDockerAsync(
            target,
            register: false,
            name => Localizer.Instance.Format("ProgressUnregisteringDocker", name),
            (name, restart) => Service.UnregisterDocker(new UnregisterDockerDto
            {
                InstanceName = name,
                Restart = restart,
            }));
    }

    private async Task<WorkflowResult<TResponse>> RunDockerAsync<TResponse>(
        string? target,
        bool register,
        Func<string, string> progressMessage,
        Func<string, bool, TResponse> execute)
    {
        (IReadOnlyList<WslIndexDto> rows, WorkflowResult<TResponse>? error) =
            await LoadRowsAsync<TResponse>();

        if (error is not null)
        {
            return error;
        }

        List<WslIndexDto> live = [.. rows.Where(row => !row.IsArchive)];
        string name;

        if (!string.IsNullOrEmpty(target))
        {
            WslIndexDto? row = live.Find(item => string.Equals(item.Name, target, StringComparison.OrdinalIgnoreCase));

            if (row is null)
            {
                return WorkflowResults.Failed<TResponse>(target, Localizer.Instance["NotAnInstance"]);
            }

            DockerTargetStatus status = DockerRules.Status(row.Docker, register);

            if (status != DockerTargetStatus.Eligible)
            {
                string reason = status switch
                {
                    DockerTargetStatus.AlreadyRegistered => Localizer.Instance["DockerTargetAlreadyRegistered"],
                    DockerTargetStatus.NotRegistered => Localizer.Instance["DockerTargetNotRegistered"],
                    DockerTargetStatus.Unknown => Localizer.Instance["DockerTargetUnknown"],
                    DockerTargetStatus.Eligible => string.Empty,
                    _ => Localizer.Instance["DockerTargetUnknown"],
                };

                return WorkflowResults.Failed<TResponse>(target, reason);
            }

            name = target;
        }
        else
        {
            List<WslIndexDto> candidates = [.. live.Where(row => DockerRules.IsCandidate(row, register))];

            if (candidates.Count == 0)
            {
                string noTargetMessage = live.Count > 0 &&
                                         live.TrueForAll(row =>
                                             DockerRules.Status(row.Docker, register) == DockerTargetStatus.Unknown)
                    ? Localizer.Instance["DockerTargetUnknown"]
                    : Localizer.Instance["NoDockerCandidate"];

                return WorkflowResults.NoTarget<TResponse>(noTargetMessage);
            }

            string? picked = _interaction.PickInstance(candidates);

            if (string.IsNullOrEmpty(picked))
            {
                return WorkflowResults.Cancelled<TResponse>(string.Empty);
            }

            name = picked;
        }

        bool? restart = _interaction.PromptDocker(name, register);

        if (restart is null)
        {
            return WorkflowResults.Cancelled<TResponse>(name);
        }

        ExecutionStarted?.Invoke(progressMessage(name));

        try
        {
            TResponse response = await Task.Run(() => execute(name, restart.Value));

            return WorkflowResults.Success(name, response);
        }
        catch (Exception exception) when (IsHandledFailure(exception))
        {
            return WorkflowResults.Failed<TResponse>(name, exception.ToMessage());
        }
    }
}
