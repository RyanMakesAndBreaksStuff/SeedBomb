using SeedBomb.Core.Contracts;
using SeedBomb.Services.Generation;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class Generation : IWpfGenerationService
{
    private TaskCompletionSource<GenerationResult>? _pending;
    private IReadOnlyList<ProgressUpdate> _updates = [];

    public void Hold(IReadOnlyList<ProgressUpdate> updates)
    {
        _updates = updates;
        _pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public bool IsHeld => _pending is { Task.IsCompleted: false };

    public void Release(GenerationResult? result = null)
    {
        if (result is null)
            _pending?.TrySetCanceled();
        else
            _pending?.TrySetResult(result);
        _pending = null;
    }

    public Task<GenerationResult> GenerateAsync(
        GenerationConfig config, IProgress<ProgressUpdate> progress, CancellationToken ct = default)
    {
        foreach (var update in _updates)
            progress.Report(update);
        return _pending?.Task ?? Task.FromResult(FakeData.CreateResult());
    }
}
