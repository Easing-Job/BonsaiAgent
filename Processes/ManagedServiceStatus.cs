namespace BonsaiAgent.Processes;

public sealed record ManagedServiceStatus(
    string Name,
    bool Online,
    bool Managed,
    bool Starting,
    int? Pid,
    string Url,
    string Detail);
