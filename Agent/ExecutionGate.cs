using System.Diagnostics.CodeAnalysis;

namespace BonsaiAgent.Agent;

internal sealed class ExecutionGate
{
    private readonly object _lock = new();
    private ActiveExecution? _active;

    private sealed class ActiveExecution(string runId, CancellationTokenSource cts)
    {
        public string RunId { get; } = runId;
        public CancellationTokenSource Cts { get; } = cts;
        public string Stage { get; set; } = "Iniciando…";
        public bool Stopping { get; set; }
    }

    public object? ToDto()
    {
        lock (_lock)
        {
            return _active is null ? null : new
            {
                runId = _active.RunId,
                stage = _active.Stage,
                stopping = _active.Stopping
            };
        }
    }

    public bool IsBusy
    {
        get { lock (_lock) return _active is not null; }
    }

    public bool TryBegin(string runId, [NotNullWhen(true)] out CancellationTokenSource? cts)
    {
        lock (_lock)
        {
            if (_active is not null)
            {
                cts = null;
                return false;
            }

            cts = new CancellationTokenSource();
            _active = new ActiveExecution(runId, cts);
            return true;
        }
    }

    public bool RequestPause(string runId)
    {
        lock (_lock)
        {
            if (_active is null || _active.RunId != runId) return false;
            _active.Stopping = true;
            _active.Stage = "Pausando…";
            _active.Cts.Cancel();
            return true;
        }
    }

    public void SetStage(string stage)
    {
        lock (_lock)
        {
            if (_active is not null) _active.Stage = stage;
        }
    }

    public void EndIfCurrent(string runId)
    {
        lock (_lock)
        {
            if (_active?.RunId == runId) _active = null;
        }
    }
}
