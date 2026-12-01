namespace BonsaiAgent.Domain;

public class AgentRun
{
    private readonly object _lock = new();
    private readonly List<RunStep> _tasks = [];

    private List<ChatMessage>? _transcript;

    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string ConversationId { get; }
    public string Objective { get; }
    public string Status { get; private set; } = "running"; // planning | running | completed | blocked
    public string? Reason { get; private set; }
    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;

    public bool HasTranscript
    {
        get { lock (_lock) return _transcript is { Count: > 0 }; }
    }

    public AgentRun(string conversationId, string objective)
    {
        ConversationId = conversationId;
        Objective = objective;
    }

    public RunStep AddStep(string objective, string status = "running")
    {
        lock (_lock)
        {
            var step = new RunStep { Objective = objective, Status = status };
            _tasks.Add(step);
            UpdatedAt = DateTime.UtcNow;
            return step;
        }
    }

    public void UpdateStep(RunStep step, string status, string? result = null)
    {
        lock (_lock)
        {
            step.Status = status;
            if (result is not null) step.Result = result;
            UpdatedAt = DateTime.UtcNow;
        }
    }

    public void Complete(string finalAnswer)
    {
        lock (_lock)
        {
            Status = "completed";
            Reason = null;
            _tasks.Add(new RunStep { Objective = "Resposta final", Status = "completed", Result = finalAnswer });
            UpdatedAt = DateTime.UtcNow;
        }
    }

    public void Block(string reason)
    {
        lock (_lock)
        {
            Status = "blocked";
            Reason = reason;
            UpdatedAt = DateTime.UtcNow;
        }
    }

    public void MarkRunning()
    {
        lock (_lock)
        {
            Status = "running";
            Reason = null;
            UpdatedAt = DateTime.UtcNow;
        }
    }

    public void Pause(string reason = "Execução pausada pelo usuário.")
    {
        lock (_lock)
        {
            Status = "running";
            Reason = reason;
            UpdatedAt = DateTime.UtcNow;
        }
    }

    // Mensagens depois do system prompt. Retomar reutiliza esta lista em vez de recomeçar o objetivo.
    public void SaveTranscript(IEnumerable<ChatMessage> messages)
    {
        lock (_lock)
        {
            _transcript = messages.Where(m => !string.Equals(m.Role, "system", StringComparison.OrdinalIgnoreCase)).ToList();
            UpdatedAt = DateTime.UtcNow;
        }
    }

    public List<ChatMessage> CopyTranscript()
    {
        lock (_lock) return _transcript is null ? [] : [.. _transcript];
    }

    public object ToDto()
    {
        lock (_lock)
        {
            return new
            {
                id = Id,
                objective = Objective,
                status = Status,
                reason = Reason,
                updated = UpdatedAt.ToString("O"),
                tasks = _tasks.Select(t => new
                {
                    id = t.Id,
                    objective = t.Objective,
                    status = t.Status,
                    result = t.Result
                }).ToArray()
            };
        }
    }
}
