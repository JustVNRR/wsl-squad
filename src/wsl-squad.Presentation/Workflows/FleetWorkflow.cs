using WslSquad.Core.Dtos;
using WslSquad.Core.Exceptions;
using WslSquad.Core.Services;
using WslSquad.Presentation.Localization;
using WslSquad.Core.Validation;

namespace WslSquad.Presentation.Workflows;

public interface IFleetWorkflow
{
    Task<WorkflowResult<MigrateResponseDto>> MigrateRootAsync(string? target);

    WorkflowResult<WslConfigResponseDto> OpenWslConfig();
}

public interface IFleetInteraction
{
    string? AskRoot(string currentRoot);

    void ShowSameFolder();

    void ShowTargetProblem(string problem);

    void ShowLead();
}

public sealed class FleetWorkflow : IFleetWorkflow
{
    private readonly IFleetService _service;
    private readonly IFleetInteraction? _interaction;
    private readonly Action<string>? _executionStarted;

    public FleetWorkflow(
        IFleetService service,
        IFleetInteraction? interaction = null,
        Action<string>? executionStarted = null)
    {
        _service = service;
        _interaction = interaction;
        _executionStarted = executionStarted;
    }

    public async Task<WorkflowResult<MigrateResponseDto>> MigrateRootAsync(string? target)
    {
        string destination;

        if (string.IsNullOrEmpty(target))
        {
            if (_interaction is null)
            {
                return WorkflowResults.Failed<MigrateResponseDto>(
                    string.Empty,
                    Localizer.Instance["ErrorNoDestination"]);
            }

            string root;

            try
            {
                root = await Task.Run(() => _service.GetRoot());
            }
            catch (Exception exception) when (WorkflowBase.IsHandledFailure(exception))
            {
                return WorkflowResults.Failed<MigrateResponseDto>(string.Empty, exception.ToMessage());
            }

            bool chosen = false;
            destination = string.Empty;

            while (!chosen)
            {
                string? answer = _interaction.AskRoot(root);

                if (string.IsNullOrEmpty(answer))
                {
                    return WorkflowResults.Cancelled<MigrateResponseDto>(string.Empty);
                }

                string candidate = Normalize(answer);

                if (string.Equals(candidate, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    _interaction.ShowSameFolder();

                    continue;
                }

                FleetTargetProblem problem = FleetTargetRules.Test(candidate);

                if (problem != FleetTargetProblem.None)
                {
                    _interaction.ShowTargetProblem(problem.ToMessage(candidate)!);

                    continue;
                }

                destination = candidate;
                chosen = true;
            }
        }
        else
        {
            destination = Normalize(target);
            FleetTargetProblem problem = FleetTargetRules.Test(destination);

            if (problem != FleetTargetProblem.None)
            {
                return WorkflowResults.Failed<MigrateResponseDto>(
                    destination,
                    problem.ToMessage(destination)!);
            }
        }

        _interaction?.ShowLead();
        _executionStarted?.Invoke(Localizer.Instance.Format("ProgressMovingFleet", destination));

        try
        {
            MigrateResponseDto response = await Task.Run(() => _service.Migrate(destination));

            return WorkflowResults.Success(destination, response);
        }
        catch (FleetTargetException exception)
        {
            return WorkflowResults.Failed<MigrateResponseDto>(
                destination,
                exception.Problem.ToMessage(exception.Target)!);
        }
        catch (Exception exception) when (WorkflowBase.IsHandledFailure(exception))
        {
            return WorkflowResults.Failed<MigrateResponseDto>(destination, exception.ToMessage());
        }
    }

    public WorkflowResult<WslConfigResponseDto> OpenWslConfig()
    {
        try
        {
            WslConfigResponseDto response = _service.WslConfig();

            return WorkflowResults.Success(response.Path ?? string.Empty, response);
        }
        catch (Exception exception) when (WorkflowBase.IsHandledFailure(exception))
        {
            return WorkflowResults.Failed<WslConfigResponseDto>(string.Empty, exception.ToMessage());
        }
    }

    private static string Normalize(string target)
    {
        return target.Trim().Trim('"').TrimEnd('\\');
    }
}
