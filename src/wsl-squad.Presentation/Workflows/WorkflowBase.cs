using System.ComponentModel;

using WslSquad.Core.Dtos;
using WslSquad.Core.Services;
using WslSquad.Presentation.Localization;

namespace WslSquad.Presentation.Workflows;

public abstract class WorkflowBase
{
    protected WorkflowBase(
        IInstanceService service,
        Action<string>? executionStarted)
    {
        Service = service;
        ExecutionStarted = executionStarted;
    }

    protected IInstanceService Service { get; }

    protected Action<string>? ExecutionStarted { get; }

    internal static bool IsHandledFailure(Exception exception)
    {
        return exception is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception;
    }

    protected async Task<(IReadOnlyList<WslIndexDto> Rows, WorkflowResult<T>? Error)> LoadRowsAsync<T>()
    {
        try
        {
            IReadOnlyList<WslIndexDto> rows = await Task.Run(() => Service.GetAll());

            return (rows, null);
        }
        catch (Exception exception) when (IsHandledFailure(exception))
        {
            return ([], WorkflowResults.Failed<T>(string.Empty, exception.ToMessage()));
        }
    }

    protected async Task<(string? Name, WorkflowResult<T>? Error)> PickTargetAsync<T>(
        string? target,
        bool archives,
        Func<IReadOnlyList<WslIndexDto>, string?> pick,
        string noTargetMessage)
    {
        if (!string.IsNullOrEmpty(target))
        {
            return (target, null);
        }

        (IReadOnlyList<WslIndexDto> rows, WorkflowResult<T>? error) = await LoadRowsAsync<T>();

        if (error is not null)
        {
            return (null, error);
        }

        return PickTarget<T>(target, rows, archives, pick, noTargetMessage);
    }

    protected static (string? Name, WorkflowResult<T>? Error) PickTarget<T>(
        string? target,
        IReadOnlyList<WslIndexDto> rows,
        bool archives,
        Func<IReadOnlyList<WslIndexDto>, string?> pick,
        string noTargetMessage)
    {
        if (!string.IsNullOrEmpty(target))
        {
            if (rows.Count > 0 &&
                !rows.Any(row => row.IsArchive == archives && string.Equals(row.Name, target, StringComparison.OrdinalIgnoreCase)))
            {
                return (null, WorkflowResults.Failed<T>(
                    target,
                    archives ? Localizer.Instance["NotAnArchive"] : Localizer.Instance["NotAnInstance"]));
            }

            return (target, null);
        }

        List<WslIndexDto> candidates = [.. rows.Where(row => row.IsArchive == archives)];

        if (candidates.Count == 0)
        {
            return (null, WorkflowResults.NoTarget<T>(noTargetMessage));
        }

        string? picked = pick(candidates);

        return string.IsNullOrEmpty(picked)
            ? (null, WorkflowResults.Cancelled<T>(string.Empty))
            : (picked, null);
    }
}
