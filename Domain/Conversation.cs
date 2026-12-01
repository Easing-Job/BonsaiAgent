namespace BonsaiAgent.Domain;

public class Conversation
{
    private readonly object _lock = new();
    private readonly List<AgentRun> _runs = [];
    public List<ChatMessage> History { get; } = [];

    public string Id { get; } = Guid.NewGuid().ToString("N"); // 32 hex chars (compatível com app.js)
    public string Title { get; private set; }
    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;

    public Conversation(string title)
    {
        Title = title.Length <= 80 ? title : title[..80] + "…";
    }

    public AgentRun AddRun(string objective)
    {
        lock (_lock)
        {
            var run = new AgentRun(Id, objective);
            _runs.Add(run);
            UpdatedAt = DateTime.UtcNow;
            return run;
        }
    }

    public AgentRun[] GetRuns()
    {
        lock (_lock) return [.. _runs];
    }

    public string? LatestRunId
    {
        get { lock (_lock) return _runs.LastOrDefault()?.Id; }
    }

    public void Touch()
    {
        lock (_lock) UpdatedAt = DateTime.UtcNow;
    }
}
