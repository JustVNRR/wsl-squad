using WslSquad.Core.Dtos;
using WslSquad.Core.Services;
using WslSquad.Presentation.Localization;

namespace WslSquad.Presentation.Workflows;

public sealed class InstanceStorageWorkflow : WorkflowBase
{
    private readonly IInstanceInteraction _interaction;

    public InstanceStorageWorkflow(IInstanceService service, IInstanceInteraction interaction, Action<string>? executionStarted = null)
        : base(service, executionStarted)
    {
        _interaction = interaction;
    }

    public async Task<WorkflowResult<ArchiveResponseDto>> ArchiveAsync(string? target)
    {
        (IReadOnlyList<WslIndexDto> rows, WorkflowResult<ArchiveResponseDto>? error) = await LoadRowsAsync<ArchiveResponseDto>();

        if (error is not null)
        {
            return error;
        }

        (string? name, WorkflowResult<ArchiveResponseDto>? selectionError) =
            PickTarget<ArchiveResponseDto>(
                target,
                rows,
                archives: false,
                _interaction.PickInstance,
                Localizer.Instance["NoInstanceAvailable"]);

        if (selectionError is not null)
        {
            return selectionError;
        }

        string instance = name!;
        bool replacesArchive = rows.Any(row =>
            row.IsArchive && string.Equals(row.Name, $"{instance}_archive", StringComparison.OrdinalIgnoreCase));
        ArchiveDto? request = _interaction.PromptArchive(instance, replacesArchive);

        if (request is null)
        {
            return WorkflowResults.Cancelled<ArchiveResponseDto>(instance);
        }

        ExecutionStarted?.Invoke(Localizer.Instance.Format("ProgressArchiving", instance));

        try
        {
            ArchiveResponseDto response = await Task.Run(() => Service.Archive(request));

            return WorkflowResults.Success(instance, response);
        }
        catch (Exception exception) when (IsHandledFailure(exception))
        {
            return WorkflowResults.Failed<ArchiveResponseDto>(instance, exception.ToMessage());
        }
    }

    public async Task<WorkflowResult<CompactResponseDto>> CompactAsync(string? target)
    {
        (IReadOnlyList<WslIndexDto> rows, WorkflowResult<CompactResponseDto>? error) = await LoadRowsAsync<CompactResponseDto>();

        if (error is not null)
        {
            return error;
        }

        (string? name, WorkflowResult<CompactResponseDto>? selectionError) =
            PickTarget<CompactResponseDto>(
                target,
                rows,
                archives: false,
                _interaction.PickInstance,
                Localizer.Instance["NoInstanceAvailable"]);

        if (selectionError is not null)
        {
            return selectionError;
        }

        string instance = name!;
        bool replacesArchive = rows.Any(row =>
            row.IsArchive && string.Equals(row.Name, $"{instance}_archive", StringComparison.OrdinalIgnoreCase));
        CompactDto? request = _interaction.PromptCompact(instance, replacesArchive);

        if (request is null)
        {
            return WorkflowResults.Cancelled<CompactResponseDto>(instance);
        }

        ExecutionStarted?.Invoke(Localizer.Instance.Format("ProgressCompacting", instance));

        try
        {
            CompactResponseDto response = await Task.Run(() => Service.Compact(request));

            return WorkflowResults.Success(instance, response);
        }
        catch (Exception exception) when (IsHandledFailure(exception))
        {
            return WorkflowResults.Failed<CompactResponseDto>(instance, exception.ToMessage());
        }
    }

    public async Task<WorkflowResult<RestoreResponseDto>> RestoreAsync(string? target)
    {
        (IReadOnlyList<WslIndexDto> rows, WorkflowResult<RestoreResponseDto>? error) = await LoadRowsAsync<RestoreResponseDto>();

        if (error is not null)
        {
            return error;
        }

        (string? name, WorkflowResult<RestoreResponseDto>? selectionError) =
            PickTarget<RestoreResponseDto>(
                target,
                rows,
                archives: true,
                _interaction.PickArchive,
                Localizer.Instance["NoArchiveAvailable"]);

        if (selectionError is not null)
        {
            return selectionError;
        }

        string instance = name!;
        string[] taken = [.. rows
            .Where(row => !row.IsArchive && !string.IsNullOrEmpty(row.Name))
            .Select(row => row.Name!)];
        RestoreDto? request = _interaction.PromptRestore(instance, taken);

        if (request is null)
        {
            return WorkflowResults.Cancelled<RestoreResponseDto>(instance);
        }

        ExecutionStarted?.Invoke(Localizer.Instance.Format("ProgressRestoring", instance));

        try
        {
            RestoreResponseDto response = await Task.Run(() => Service.Restore(request));

            return WorkflowResults.Success(instance, response);
        }
        catch (Exception exception) when (IsHandledFailure(exception))
        {
            return WorkflowResults.Failed<RestoreResponseDto>(instance, exception.ToMessage());
        }
    }

    public async Task<WorkflowResult<DeleteArchiveResponseDto>> DeleteArchiveAsync(string? target)
    {
        (string? name, WorkflowResult<DeleteArchiveResponseDto>? error) =
            await PickTargetAsync<DeleteArchiveResponseDto>(
                target,
                archives: true,
                _interaction.PickArchive,
                Localizer.Instance["NoArchiveAvailable"]);

        if (error is not null)
        {
            return error;
        }

        string archive = name!;

        if (!_interaction.PromptDeleteArchive(archive))
        {
            return WorkflowResults.Cancelled<DeleteArchiveResponseDto>(archive);
        }

        ExecutionStarted?.Invoke(Localizer.Instance.Format("ProgressDeletingArchive", archive));

        try
        {
            DeleteArchiveResponseDto response = await Task.Run(() => Service.DeleteArchive(archive));

            return WorkflowResults.Success(archive, response);
        }
        catch (Exception exception) when (IsHandledFailure(exception))
        {
            return WorkflowResults.Failed<DeleteArchiveResponseDto>(archive, exception.ToMessage());
        }
    }
}
