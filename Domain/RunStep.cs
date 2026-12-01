namespace BonsaiAgent.Domain;

public class RunStep
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public string Objective { get; set; } = "";
    public string Status { get; set; } = "running"; // pending | running | completed | blocked
    public string? Result { get; set; }
}
