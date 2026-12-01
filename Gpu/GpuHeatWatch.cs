namespace BonsaiAgent.Gpu;

public sealed class GpuHeatWatch : IDisposable
{
    private readonly CancellationTokenSource _cts;
    private volatile bool _tripped;

    internal GpuHeatWatch(CancellationTokenSource cts) => _cts = cts;

    internal Task Loop { get; set; } = Task.CompletedTask;
    public CancellationToken Token => _cts.Token;
    public bool Tripped => _tripped;

    internal void MarkTripped() => _tripped = true;

    public void Dispose()
    {
        try { if (!_cts.IsCancellationRequested) _cts.Cancel(); } catch (ObjectDisposedException) { }
        try { _cts.Dispose(); } catch (ObjectDisposedException) { }
    }
}
